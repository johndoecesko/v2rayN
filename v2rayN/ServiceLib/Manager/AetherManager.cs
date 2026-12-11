using System.Diagnostics;
using System.IO.Compression;
using System.Net.Sockets;
using System.Runtime.InteropServices;

namespace ServiceLib.Manager;

/// <summary>
/// Manages the external CluvexStudio/Aether WARP MASQUE binary as a built-in fallback channel
/// exposing a local SOCKS5 proxy at 127.0.0.1:1819.
/// </summary>
public sealed class AetherManager
{
    public const string BindHost = "127.0.0.1";
    public const int BindPort = 1819;
    public const string ProfileRemarks = "Aether WARP (резерв)";

    private static readonly Lazy<AetherManager> _instance = new(() => new());
    public static AetherManager Instance => _instance.Value;

    private readonly SemaphoreSlim _gate = new(1, 1);
    private readonly object _logLock = new();
    private readonly Queue<string> _recentOutput = new();

    private Process? _process;

    public static string ExePath => Utils.GetBinPath(Utils.GetExeName("aether"), "aether");
    public static string ConfigPath => Utils.GetConfigPath("aether.toml");

    public bool IsInstalled => File.Exists(ExePath);
    public bool IsRunning => _process is { HasExited: false };

    public async Task<(bool Success, string Error)> DownloadAsync(CancellationToken ct = default)
    {
        var asset = GetAssetName();
        if (asset == null)
        {
            return (false, "Автоскачивание Aether не поддерживается для этой архитектуры");
        }

        var url = $"https://github.com/CluvexStudio/Aether/releases/latest/download/{asset}";
        var targetDir = Path.GetDirectoryName(ExePath)!;
        Directory.CreateDirectory(targetDir);
        var tmpFile = Path.Combine(Path.GetTempPath(), $"tropa-aether-{Guid.NewGuid():N}-{asset}");

        try
        {
            using var http = new HttpClient { Timeout = TimeSpan.FromSeconds(120) };
            http.DefaultRequestHeaders.UserAgent.ParseAdd("Tropa/8.2");

            using var resp = await http.GetAsync(url, HttpCompletionOption.ResponseHeadersRead, ct);
            if (!resp.IsSuccessStatusCode)
            {
                return (false, $"Не удалось скачать Aether ({(int)resp.StatusCode})");
            }

            await using (var fs = File.Create(tmpFile))
            {
                await resp.Content.CopyToAsync(fs, ct);
            }

            if (asset.EndsWith(".zip", StringComparison.OrdinalIgnoreCase))
            {
                using var archive = ZipFile.OpenRead(tmpFile);
                var entry = archive.Entries.FirstOrDefault(e =>
                    e.Name.Equals("aether.exe", StringComparison.OrdinalIgnoreCase)
                    || e.Name.Equals("aether", StringComparison.OrdinalIgnoreCase));
                if (entry == null)
                {
                    return (false, "В архиве Aether не найден исполняемый файл");
                }
                entry.ExtractToFile(ExePath, overwrite: true);
            }
            else
            {
                using var tar = Process.Start(new ProcessStartInfo
                {
                    FileName = "tar",
                    Arguments = $"-xzf \"{tmpFile}\" -C \"{targetDir}\"",
                    UseShellExecute = false,
                    CreateNoWindow = true,
                    RedirectStandardError = true,
                });
                if (tar == null)
                {
                    return (false, "Не удалось запустить tar для распаковки Aether");
                }
                await tar.WaitForExitAsync(ct);
                if (tar.ExitCode != 0)
                {
                    var err = await tar.StandardError.ReadToEndAsync(ct);
                    return (false, string.IsNullOrWhiteSpace(err) ? "Ошибка распаковки Aether" : err.Trim());
                }
                if (Utils.IsNonWindows() && File.Exists(ExePath))
                {
                    await Utils.SetLinuxChmod(ExePath);
                }
            }

            if (!File.Exists(ExePath))
            {
                return (false, "Исполняемый файл Aether не найден после распаковки");
            }

            Logging.SaveLog($"Aether downloaded to {ExePath}");
            return (true, string.Empty);
        }
        catch (Exception ex)
        {
            return (false, $"Ошибка загрузки Aether: {ex.Message}");
        }
        finally
        {
            try
            {
                if (File.Exists(tmpFile))
                {
                    File.Delete(tmpFile);
                }
            }
            catch
            {
                // Ignore temp cleanup error
            }
        }
    }

    public async Task<(bool Success, string Message)> StartAsync(bool useHttp2 = false, CancellationToken ct = default)
    {
        await _gate.WaitAsync(ct);
        try
        {
            if (!IsInstalled)
            {
                var (dlOk, dlErr) = await DownloadAsync(ct);
                if (!dlOk)
                {
                    return (false, dlErr);
                }
            }

            if (IsRunning)
            {
                return (true, string.Empty);
            }

            var cfgDir = Path.GetDirectoryName(ConfigPath);
            if (!string.IsNullOrEmpty(cfgDir))
            {
                Directory.CreateDirectory(cfgDir);
            }

            lock (_logLock)
            {
                _recentOutput.Clear();
            }

            var args = $"--masque --scan balanced --quick-reconnect --bind {BindHost}:{BindPort} --config \"{ConfigPath}\"";
            if (useHttp2)
            {
                args += " --h2";
            }

            var proc = new Process
            {
                StartInfo = new ProcessStartInfo
                {
                    FileName = ExePath,
                    Arguments = args,
                    WorkingDirectory = Path.GetDirectoryName(ExePath)!,
                    UseShellExecute = false,
                    CreateNoWindow = true,
                    RedirectStandardOutput = true,
                    RedirectStandardError = true,
                },
                EnableRaisingEvents = true,
            };

            proc.OutputDataReceived += (_, e) => RecordOutput(e.Data);
            proc.ErrorDataReceived += (_, e) => RecordOutput(e.Data);

            if (!proc.Start())
            {
                proc.Dispose();
                return (false, "Не удалось запустить процесс Aether");
            }

            proc.BeginOutputReadLine();
            proc.BeginErrorReadLine();
            _process = proc;

            // Wait up to 12 seconds for SOCKS5 listener; endpoint scanning may continue longer on censored networks.
            for (var i = 0; i < 40; i++)
            {
                ct.ThrowIfCancellationRequested();

                if (proc.HasExited)
                {
                    var exitCode = proc.ExitCode;
                    _process = null;
                    proc.Dispose();
                    var detail = GetLastOutputLine();
                    return (false, string.IsNullOrEmpty(detail) ? $"Aether завершился с кодом {exitCode}" : detail);
                }

                if (await IsPortOpenAsync(BindHost, BindPort, 250))
                {
                    Logging.SaveLog($"Aether started on {BindHost}:{BindPort} (h2={useHttp2})");
                    return (true, string.Empty);
                }

                await Task.Delay(300, ct);
            }

            Logging.SaveLog($"Aether started and scanning endpoints (h2={useHttp2})");
            return (true, "Aether запущен, подбирает рабочий шлюз…");
        }
        finally
        {
            _gate.Release();
        }
    }

    public async Task<string> EnsureAndSelectProfileAsync()
    {
        var existing = await ConfigDbQuery.GetProfileItemViaRemarks(ProfileRemarks);
        if (existing is { ConfigType: EConfigType.SOCKS })
        {
            existing.Address = BindHost;
            existing.Port = BindPort;
            await ConfigDbHandler.AddSocksServer(existing, true);
            await ConfigTextHandler.SetDefaultServerIndex(existing.IndexId);
            return existing.IndexId;
        }

        var profile = new ProfileItem
        {
            ConfigType = EConfigType.SOCKS,
            Remarks = ProfileRemarks,
            Address = BindHost,
            Port = BindPort,
        };
        await ConfigDbHandler.AddSocksServer(profile, true);
        await ConfigTextHandler.SetDefaultServerIndex(profile.IndexId);
        return profile.IndexId;
    }

    public async Task StopAsync()
    {
        await _gate.WaitAsync();
        try
        {
            if (_process != null)
            {
                try
                {
                    if (!_process.HasExited)
                    {
                        _process.Kill(entireProcessTree: true);
                    }
                }
                catch
                {
                    // Ignore process termination errors
                }
                finally
                {
                    _process.Dispose();
                    _process = null;
                }
                Logging.SaveLog("Aether stopped");
            }
        }
        finally
        {
            _gate.Release();
        }
    }

    private void RecordOutput(string? line)
    {
        if (string.IsNullOrWhiteSpace(line))
        {
            return;
        }
        lock (_logLock)
        {
            if (_recentOutput.Count >= 12)
            {
                _recentOutput.Dequeue();
            }
            _recentOutput.Enqueue(line.Trim());
        }
    }

    private string GetLastOutputLine()
    {
        lock (_logLock)
        {
            return _recentOutput.Count > 0 ? _recentOutput.Last() : string.Empty;
        }
    }

    private static async Task<bool> IsPortOpenAsync(string host, int port, int timeoutMs)
    {
        try
        {
            using var client = new TcpClient();
            using var cts = new CancellationTokenSource(timeoutMs);
            await client.ConnectAsync(host, port, cts.Token);
            return true;
        }
        catch
        {
            return false;
        }
    }

    private static string? GetAssetName()
    {
        var arch = RuntimeInformation.OSArchitecture;
        if (Utils.IsWindows())
        {
            return arch == Architecture.X64 ? "aether-windows-x86_64.zip" : null;
        }
        if (OperatingSystem.IsMacOS())
        {
            return arch switch
            {
                Architecture.Arm64 => "aether-macos-arm64.tar.gz",
                Architecture.X64 => "aether-macos-x86_64.tar.gz",
                _ => null,
            };
        }
        if (Utils.IsLinux())
        {
            return arch == Architecture.X64 ? "aether-linux-x86_64.tar.gz" : null;
        }
        return null;
    }
}
