using System.Diagnostics;

namespace ServiceLib.Manager;

/// <summary>
/// Windows Defender Firewall Kill Switch: blocks all outbound traffic except local/LAN/DHCP
/// and Tropa's VPN core executables, automatically cleaning up on exit or post-crash restart.
/// </summary>
public sealed class KillSwitchManager
{
    private const string RulePrefix = "Tropa-KillSwitch-";
    private const string RuleAllowLocal = RulePrefix + "Allow-Local";
    private const string RuleAllowDhcp = RulePrefix + "Allow-DHCP";
    private const string RuleAllowCorePrefix = RulePrefix + "Allow-Core-";
    private const string MarkerFileName = "killswitch.active";

    private static readonly Lazy<KillSwitchManager> _instance = new(() => new());
    public static KillSwitchManager Instance => _instance.Value;

    private readonly SemaphoreSlim _gate = new(1, 1);

    public bool IsActive { get; private set; }

    private static string MarkerPath => Utils.GetConfigPath(MarkerFileName);

    public bool HasStaleMarker() => File.Exists(MarkerPath);

    public async Task<(bool Success, string Error)> EngageAsync()
    {
        if (!Utils.IsWindows())
        {
            return (false, "Kill Switch поддерживается только в Windows");
        }

        if (!Utils.IsAdministrator())
        {
            return (false, "Для Kill Switch требуются права администратора");
        }

        await _gate.WaitAsync();
        try
        {
            await RemoveRulesInternalAsync();

            var corePaths = GetCoreExePaths();
            if (corePaths.Count == 0)
            {
                return (false, "Не найдены исполняемые файлы VPN-ядра");
            }

            var (okLocal, errLocal) = await RunNetshAsync(
                $"advfirewall firewall add rule name=\"{RuleAllowLocal}\" dir=out action=allow remoteip=127.0.0.0/8,::1,10.0.0.0/8,172.16.0.0/12,192.168.0.0/16,169.254.0.0/16,fe80::/10,fc00::/7 enable=yes");
            if (!okLocal)
            {
                await DisengageInternalAsync();
                return (false, errLocal);
            }

            var (okDhcp, errDhcp) = await RunNetshAsync(
                $"advfirewall firewall add rule name=\"{RuleAllowDhcp}\" dir=out action=allow protocol=UDP remoteport=67-68 enable=yes");
            if (!okDhcp)
            {
                await DisengageInternalAsync();
                return (false, errDhcp);
            }

            for (var i = 0; i < corePaths.Count; i++)
            {
                var ruleName = $"{RuleAllowCorePrefix}{i}";
                var (okCore, errCore) = await RunNetshAsync(
                    $"advfirewall firewall add rule name=\"{ruleName}\" dir=out action=allow program=\"{corePaths[i]}\" enable=yes");
                if (!okCore)
                {
                    await DisengageInternalAsync();
                    return (false, errCore);
                }
            }

            var (okPolicy, errPolicy) = await RunNetshAsync(
                "advfirewall set allprofiles firewallpolicy blockinbound,blockoutbound");
            if (!okPolicy)
            {
                await DisengageInternalAsync();
                return (false, errPolicy);
            }

            try
            {
                var markerDir = Path.GetDirectoryName(MarkerPath);
                if (!string.IsNullOrEmpty(markerDir))
                {
                    Directory.CreateDirectory(markerDir);
                }
                await File.WriteAllTextAsync(MarkerPath, DateTime.UtcNow.ToString("O"));
            }
            catch
            {
                // Non-fatal: firewall rules are already active.
            }

            IsActive = true;
            Logging.SaveLog($"KillSwitch engaged ({corePaths.Count} core binaries allowed)");
            return (true, string.Empty);
        }
        finally
        {
            _gate.Release();
        }
    }

    public async Task DisengageAsync()
    {
        if (!Utils.IsWindows() || !Utils.IsAdministrator())
        {
            TryDeleteMarker();
            IsActive = false;
            return;
        }

        await _gate.WaitAsync();
        try
        {
            await DisengageInternalAsync();
        }
        finally
        {
            _gate.Release();
        }
    }

    private async Task DisengageInternalAsync()
    {
        await RunNetshAsync("advfirewall set allprofiles firewallpolicy blockinbound,allowoutbound");
        await RemoveRulesInternalAsync();
        TryDeleteMarker();
        IsActive = false;
        Logging.SaveLog("KillSwitch disengaged");
    }

    private static async Task RemoveRulesInternalAsync()
    {
        var ruleNames = new HashSet<string>(StringComparer.OrdinalIgnoreCase)
        {
            RuleAllowLocal,
            RuleAllowDhcp,
        };

        for (var i = 0; i < 32; i++)
        {
            ruleNames.Add($"{RuleAllowCorePrefix}{i}");
        }

        // Also scan active rules to catch any extra Tropa-KillSwitch-* entries regardless of OS locale.
        var (okShow, output) = await RunNetshCaptureAsync("advfirewall firewall show rule name=all");
        if (okShow && !string.IsNullOrEmpty(output))
        {
            foreach (var rawLine in output.Split(['\r', '\n'], StringSplitOptions.RemoveEmptyEntries))
            {
                var idx = rawLine.IndexOf(RulePrefix, StringComparison.OrdinalIgnoreCase);
                if (idx >= 0)
                {
                    var name = rawLine[idx..].Trim();
                    if (!string.IsNullOrEmpty(name))
                    {
                        ruleNames.Add(name);
                    }
                }
            }
        }

        foreach (var name in ruleNames)
        {
            await RunNetshAsync($"advfirewall firewall delete rule name=\"{name}\"");
        }
    }

    private static List<string> GetCoreExePaths()
    {
        var paths = new HashSet<string>(StringComparer.OrdinalIgnoreCase);

        foreach (var info in CoreInfoManager.Instance.GetCoreInfo())
        {
            if (info.CoreType == ECoreType.v2rayN || info.CoreExes == null)
            {
                continue;
            }

            foreach (var exeName in info.CoreExes)
            {
                var fullPath = Utils.GetBinPath(Utils.GetExeName(exeName), info.CoreType.ToString());
                if (File.Exists(fullPath))
                {
                    paths.Add(fullPath);
                }
            }
        }

        // Allow Tropa itself and AmazTool updater to download Aether, update subscriptions, and check IP.
        if (!string.IsNullOrEmpty(Environment.ProcessPath) && File.Exists(Environment.ProcessPath))
        {
            paths.Add(Environment.ProcessPath);
        }
        var tropaExe = Path.Combine(Utils.GetBaseDirectory(), Utils.GetExeName("Tropa"));
        if (File.Exists(tropaExe))
        {
            paths.Add(tropaExe);
        }
        var amazExe = Path.Combine(Utils.GetBaseDirectory(), Utils.GetExeName("AmazTool"));
        if (File.Exists(amazExe))
        {
            paths.Add(amazExe);
        }

        // Also allow optional external Aether core binary if present.
        var aetherRoot = Utils.GetBinPath("aether.exe");
        if (File.Exists(aetherRoot))
        {
            paths.Add(aetherRoot);
        }
        var aetherSub = Utils.GetBinPath("aether.exe", "aether");
        if (File.Exists(aetherSub))
        {
            paths.Add(aetherSub);
        }

        return [.. paths];
    }

    private static void TryDeleteMarker()
    {
        try
        {
            if (File.Exists(MarkerPath))
            {
                File.Delete(MarkerPath);
            }
        }
        catch
        {
            // Ignore cleanup failure
        }
    }

    private static async Task<(bool Success, string Error)> RunNetshAsync(string arguments)
    {
        var (ok, output) = await RunNetshCaptureAsync(arguments);
        return ok ? (true, string.Empty) : (false, string.IsNullOrWhiteSpace(output) ? $"netsh {arguments} failed" : output);
    }

    private static async Task<(bool Success, string Output)> RunNetshCaptureAsync(string arguments)
    {
        try
        {
            using var proc = new Process
            {
                StartInfo = new ProcessStartInfo
                {
                    FileName = "netsh",
                    Arguments = arguments,
                    UseShellExecute = false,
                    CreateNoWindow = true,
                    RedirectStandardOutput = true,
                    RedirectStandardError = true,
                }
            };

            if (!proc.Start())
            {
                return (false, "Не удалось запустить netsh");
            }

            var stdoutTask = proc.StandardOutput.ReadToEndAsync();
            var stderrTask = proc.StandardError.ReadToEndAsync();

            using var cts = new CancellationTokenSource(TimeSpan.FromSeconds(10));
            try
            {
                await proc.WaitForExitAsync(cts.Token);
            }
            catch (OperationCanceledException)
            {
                try { proc.Kill(entireProcessTree: true); } catch { }
                return (false, "Таймаут команды netsh");
            }

            var stdout = await stdoutTask;
            var stderr = await stderrTask;
            var combined = string.IsNullOrWhiteSpace(stderr) ? stdout.Trim() : stderr.Trim();
            return (proc.ExitCode == 0, combined);
        }
        catch (Exception ex)
        {
            return (false, ex.Message);
        }
    }
}
