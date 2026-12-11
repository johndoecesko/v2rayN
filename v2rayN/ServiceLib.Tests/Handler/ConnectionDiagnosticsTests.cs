using ServiceLib.ViewModels;

namespace ServiceLib.Tests.Handler;

public class ConnectionDiagnosticsTests
{
    // Realistic Xray-core and sing-box output lines (addresses are documentation ranges).
    [Test]
    [Arguments(EConnectionFault.Timeout, @"2025/03/14 21:07:12.504881 [Warning] [3958204621] app/proxyman/outbound: failed to process outbound traffic > proxy/vless/outbound: failed to find an available destination > common/retry: [dial tcp 203.0.113.10:443: i/o timeout] > common/retry: all retry attempts failed")]
    [Arguments(EConnectionFault.Timeout, @"2025/03/14 21:07:12 [Info] [1] proxy/vless/outbound: failed to find an available destination > common/retry: [dial tcp 203.0.113.10:443: connectex: A connection attempt failed because the connected party did not properly respond after a period of time, or established connection failed because connected host has failed to respond.] > common/retry: all retry attempts failed")]
    [Arguments(EConnectionFault.Timeout, @"ERROR[0042] [2785316012 10.0s] connection: open outbound connection: dial tcp 203.0.113.10:8443: connect: connection timed out")]
    [Arguments(EConnectionFault.Timeout, @"2025/03/14 21:07:12 [Info] [1] proxy/vless/outbound: failed to find an available destination > common/retry: [transport/internet/reality: failed to dial REALITY > dial tcp 203.0.113.10:443: i/o timeout]")]
    [Arguments(EConnectionFault.Refused, @"2025/03/14 21:07:12 [Info] [77] proxy/trojan: failed to find an available destination > common/retry: [dial tcp 198.51.100.7:443: connect: connection refused] > common/retry: all retry attempts failed")]
    [Arguments(EConnectionFault.Refused, @"2025/03/14 21:07:12 [Warning] [77] proxy/vmess/outbound: failed to find an available destination > dial tcp 198.51.100.7:443: connectex: No connection could be made because the target machine actively refused it.")]
    [Arguments(EConnectionFault.Reset, @"2025/03/14 21:07:12 [Info] [5] proxy/vless/outbound: connection ends > proxy/vless/encoding: failed to read response version > read tcp 192.168.1.20:51515->203.0.113.10:443: read: connection reset by peer")]
    [Arguments(EConnectionFault.Reset, @"2025/03/14 21:07:12 [Info] [5] proxy/vless/outbound: connection ends > read tcp 10.0.0.2:51515->203.0.113.10:443: wsarecv: An existing connection was forcibly closed by the remote host.")]
    [Arguments(EConnectionFault.Reset, @"ERROR[0101] [4123 1.2s] connection: open outbound connection: outbound/vless[proxy]: read tcp 10.0.0.2:60000->203.0.113.10:443: read: connection reset by peer")]
    [Arguments(EConnectionFault.DnsFailed, @"2025/03/14 21:07:12 [Info] [9] proxy/vless/outbound: failed to find an available destination > common/retry: [dial tcp: lookup vpn.example.net: no such host] > common/retry: all retry attempts failed")]
    [Arguments(EConnectionFault.DnsFailed, @"2025/03/14 21:07:12 [Info] [9] common/retry: [dial tcp: lookup vpn.example.net on 127.0.0.53:53: server misbehaving]")]
    [Arguments(EConnectionFault.DnsFailed, @"2025/03/14 21:07:12 [Info] [9] common/retry: [dial tcp: lookup vpn.example.net on 8.8.8.8:53: read udp 192.168.1.20:5353->8.8.8.8:53: i/o timeout]")]
    [Arguments(EConnectionFault.DnsFailed, @"ERROR[0005] dns: exchange failed for vpn.example.net. IN A: context deadline exceeded")]
    [Arguments(EConnectionFault.TlsHandshake, @"2025/03/14 21:07:12 [Info] [3] proxy/trojan: failed to find an available destination > transport/internet/tls: failed to perform TLS handshake > remote error: tls: handshake failure")]
    [Arguments(EConnectionFault.TlsHandshake, @"ERROR[0010] [99 3.0s] connection: open outbound connection: outbound/trojan[proxy]: TLS handshake: remote error: tls: unrecognized name")]
    [Arguments(EConnectionFault.TlsHandshake, @"2025/03/14 21:07:12 [Info] [3] proxy/vless/outbound: failed to find an available destination > tls: first record does not look like a TLS handshake")]
    [Arguments(EConnectionFault.TlsHandshake, @"Get ""https://www.google.com/generate_204"": net/http: TLS handshake timeout")]
    [Arguments(EConnectionFault.RealityFailed, @"2025/03/14 21:07:12 [Info] [4] transport/internet/reality: REALITY: processed invalid connection")]
    [Arguments(EConnectionFault.RealityFailed, @"2025/03/14 21:07:12.123 [Warning] [4] proxy/vless/outbound: failed to process > transport/internet/reality: REALITY: received real certificate (potential MITM or redirection)")]
    [Arguments(EConnectionFault.RealityFailed, @"ERROR[0020] [55 0.3s] connection: open outbound connection: outbound/vless[proxy]: reality verification failed")]
    [Arguments(EConnectionFault.RealityFailed, @"Failed to start: main: failed to load config files: [config.json] > infra/conf: failed to build outbound config with tag proxy > infra/conf: invalid ""publicKey"": wrong-key")]
    [Arguments(EConnectionFault.RealityFailed, @"FATAL[0000] initialize outbound[0]: reality: decode public_key: illegal base64 data at input byte 4")]
    [Arguments(EConnectionFault.CertificateInvalid, @"2025/03/14 21:07:12 [Info] [3] transport/internet/tls: failed to perform TLS handshake > tls: failed to verify certificate: x509: certificate signed by unknown authority")]
    [Arguments(EConnectionFault.CertificateInvalid, @"ERROR[0033] [8 0.4s] connection: outbound/trojan[proxy]: TLS handshake: x509: certificate is valid for a.example.com, not b.example.com")]
    [Arguments(EConnectionFault.CertificateInvalid, @"2025/03/14 21:07:12 [Info] [3] x509: certificate has expired or is not yet valid: current time 2025-03-14T21:07:12Z is after 2025-01-01T00:00:00Z")]
    [Arguments(EConnectionFault.AuthFailed, @"2025/03/14 21:07:12 [Info] [12] proxy/vless/encoding: invalid request user id")]
    [Arguments(EConnectionFault.AuthFailed, @"2025/03/14 21:07:12 [Info] [12] proxy/vmess/encoding: invalid user > proxy/vmess: Not Found")]
    [Arguments(EConnectionFault.AuthFailed, @"ERROR[0007] [11 0.5s] connection: open outbound connection: outbound/hysteria2[proxy]: authentication failed, status code: 404")]
    [Arguments(EConnectionFault.AuthFailed, @"2025/03/14 21:07:12 [Info] [12] proxy/shadowsocks: failed to read response > cipher: message authentication failed")]
    [Arguments(EConnectionFault.AuthFailed, @"FATAL[0000] initialize outbound[1]: unknown method: aes-512-gcm")]
    [Arguments(EConnectionFault.TransportNotFound, @"2025/03/14 21:07:12 [Info] [6] proxy/vless/outbound: failed to find an available destination > common/retry: [transport/internet/websocket: failed to dial WebSocket > transport/internet/websocket: failed to dial to (cdn.example.com/wrongpath):  404 Not Found > websocket: bad handshake]")]
    [Arguments(EConnectionFault.TransportNotFound, @"2025/03/14 21:07:12 [Info] [6] transport/internet/splithttp: failed to send download http request > unexpected status 404")]
    [Arguments(EConnectionFault.TransportNotFound, @"ERROR[0012] [9 0.2s] connection: outbound/vless[proxy]: unexpected status: 404 Not Found")]
    [Arguments(EConnectionFault.TransportNotFound, @"2025/03/14 21:07:12 [Info] [6] transport/internet/grpc/encoding: failed to send data over gRPC tunnel > rpc error: code = Unimplemented desc = unexpected HTTP status code received from server: 404 (Not Found)")]
    [Arguments(EConnectionFault.PortBusy, @"Failed to start: main: failed to start server > app/proxyman/inbound: failed to listen TCP on 10808 > transport/internet: failed to listen on address: 127.0.0.1:10808 > listen tcp 127.0.0.1:10808: bind: address already in use")]
    [Arguments(EConnectionFault.PortBusy, @"FATAL[0000] start service: start inbound/mixed[mixed-in]: listen tcp 127.0.0.1:10808: bind: Only one usage of each socket address (protocol/network address/port) is normally permitted.")]
    [Arguments(EConnectionFault.PortBusy, @"FATAL[0000] start service: start inbound/mixed[mixed-in]: listen tcp 127.0.0.1:10808: bind: An attempt was made to access a socket in a way forbidden by its access permissions.")]
    [Arguments(EConnectionFault.ConfigInvalid, @"Failed to start: main: failed to load config files: [config.json] > infra/conf/serial: failed to read config file > invalid character '}' looking for beginning of object key string")]
    [Arguments(EConnectionFault.ConfigInvalid, @"FATAL[0000] decode config at config.json: outbounds[0].tls: json: unknown field ""utls_fingerprint""")]
    [Arguments(EConnectionFault.ConfigInvalid, @"panic: runtime error: invalid memory address or nil pointer dereference")]
    [Arguments(EConnectionFault.None, @"2025/03/14 21:07:12 [Warning] core: Xray 25.3.6 started")]
    [Arguments(EConnectionFault.None, @"2025/03/14 21:07:12 [Info] [2] proxy/http: request to Method [CONNECT] Host [www.google.com:443] with URL [//www.google.com:443]")]
    [Arguments(EConnectionFault.None, @"2025/03/14 21:07:12 from 127.0.0.1:55001 accepted //www.google.com:443 [socks -> proxy]")]
    [Arguments(EConnectionFault.None, @"2025/03/14 21:07:12 [Info] [8] app/proxyman/inbound: connection ends > proxy/http: connection ends > proxy/http: failed to write response > write tcp 127.0.0.1:10809->127.0.0.1:55432: wsasend: An existing connection was forcibly closed by the remote host.")]
    [Arguments(EConnectionFault.None, @"2025/03/14 21:07:12 [Info] [8] proxy/socks: connection ends > read tcp 127.0.0.1:10808->127.0.0.1:55432: read: connection reset by peer")]
    [Arguments(EConnectionFault.None, @"2025/03/14 21:07:12 [Info] [8] proxy/freedom: failed to open connection to tcp:blocked.example.ru:443 > dial tcp 203.0.113.99:443: i/o timeout")]
    [Arguments(EConnectionFault.None, @"ERROR[0050] [7 5.0s] connection: open outbound connection: outbound/direct[direct]: dial tcp 203.0.113.99:443: i/o timeout")]
    [Arguments(EConnectionFault.None, @"ERROR[0003] [1 0.0s] connection: open outbound connection: dial tcp 127.0.0.1:10808: connect: connection refused")]
    [Arguments(EConnectionFault.None, @"INFO[0000] sing-box started (0.12s)")]
    [Arguments(EConnectionFault.None, @"2025/03/14 21:07:12 [Info] [8] app/proxyman/outbound: app/proxyman/outbound: failed to process outbound traffic > proxy/vless/outbound: connection ends > context canceled")]
    [Arguments(EConnectionFault.None, @"2025/03/14 21:07:12 [Debug] transport/internet/tls: TLS handshake complete")]
    public async Task ClassifyLine_RecognisesCoreErrors(EConnectionFault expected, string line)
    {
        await ConnectionDiagnostics.ClassifyLine(line).Should().BeEqualTo(expected);
    }

    [Test]
    public async Task ClassifyLine_EmptyInput_ReturnsNone()
    {
        await ConnectionDiagnostics.ClassifyLine(null).Should().BeEqualTo(EConnectionFault.None);
        await ConnectionDiagnostics.ClassifyLine(string.Empty).Should().BeEqualTo(EConnectionFault.None);
        await ConnectionDiagnostics.ClassifyLine("   ").Should().BeEqualTo(EConnectionFault.None);
    }

    [Test]
    public async Task Tracker_SingleNetworkError_DoesNotRaiseFault()
    {
        var tracker = new ConnectionFaultTracker();
        var now = new DateTime(2025, 3, 14, 21, 0, 0);

        var changed = tracker.OnCoreLine(TimeoutLine, now);

        await changed.Should().BeFalse();
        await tracker.Current.Should().BeEqualTo(EConnectionFault.None);
    }

    [Test]
    public async Task Tracker_RepeatedNetworkErrorsWithinWindow_RaiseFault()
    {
        var tracker = new ConnectionFaultTracker();
        var now = new DateTime(2025, 3, 14, 21, 0, 0);

        tracker.OnCoreLine(TimeoutLine, now);
        tracker.OnCoreLine(TimeoutLine, now.AddSeconds(2));
        var changed = tracker.OnCoreLine(TimeoutLine, now.AddSeconds(4));

        await changed.Should().BeTrue();
        await tracker.Current.Should().BeEqualTo(EConnectionFault.Timeout);
    }

    [Test]
    public async Task Tracker_ErrorsSpreadBeyondWindow_DoNotRaiseFault()
    {
        var tracker = new ConnectionFaultTracker();
        var now = new DateTime(2025, 3, 14, 21, 0, 0);
        var step = ConnectionFaultTracker.Window + TimeSpan.FromSeconds(1);

        tracker.OnCoreLine(TimeoutLine, now);
        tracker.OnCoreLine(TimeoutLine, now + step);
        tracker.OnCoreLine(TimeoutLine, now + step + step);

        await tracker.Current.Should().BeEqualTo(EConnectionFault.None);
    }

    [Test]
    public async Task Tracker_PortBusy_IsRaisedImmediately()
    {
        var tracker = new ConnectionFaultTracker();

        var changed = tracker.OnCoreLine(PortBusyLine, DateTime.Now);

        await changed.Should().BeTrue();
        await tracker.Current.Should().BeEqualTo(EConnectionFault.PortBusy);
    }

    [Test]
    public async Task Tracker_CoreStartFailed_DoesNotHideSpecificCause()
    {
        var tracker = new ConnectionFaultTracker();
        tracker.OnCoreLine(PortBusyLine, DateTime.Now);

        var changed = tracker.OnCoreStartFailed();

        await changed.Should().BeFalse();
        await tracker.Current.Should().BeEqualTo(EConnectionFault.PortBusy);
    }

    [Test]
    public async Task Tracker_CoreStartFailed_WithoutCause_IsConfigInvalid()
    {
        var tracker = new ConnectionFaultTracker();

        tracker.OnCoreStartFailed();

        await tracker.Current.Should().BeEqualTo(EConnectionFault.ConfigInvalid);
    }

    [Test]
    public async Task Tracker_FailedAvailability_UsesRecentLineAsCause()
    {
        var tracker = new ConnectionFaultTracker();
        var now = new DateTime(2025, 3, 14, 21, 0, 0);
        tracker.OnCoreLine(RealityLine, now);

        tracker.OnAvailability(success: false, coreRunning: true, now.AddSeconds(5));

        await tracker.Current.Should().BeEqualTo(EConnectionFault.RealityFailed);
    }

    [Test]
    public async Task Tracker_FailedAvailability_WithoutCause_IsNoTraffic()
    {
        var tracker = new ConnectionFaultTracker();

        tracker.OnAvailability(success: false, coreRunning: true, DateTime.Now);

        await tracker.Current.Should().BeEqualTo(EConnectionFault.NoTrafficAfterConnect);
    }

    [Test]
    public async Task Tracker_FailedAvailability_StaleLineIsIgnored()
    {
        var tracker = new ConnectionFaultTracker();
        var now = new DateTime(2025, 3, 14, 21, 0, 0);
        tracker.OnCoreLine(RealityLine, now);

        tracker.OnAvailability(success: false, coreRunning: true, now + ConnectionFaultTracker.CandidateLifetime + TimeSpan.FromSeconds(1));

        await tracker.Current.Should().BeEqualTo(EConnectionFault.NoTrafficAfterConnect);
    }

    [Test]
    public async Task Tracker_FailedAvailability_CoreNotRunning_ChangesNothing()
    {
        var tracker = new ConnectionFaultTracker();

        var changed = tracker.OnAvailability(success: false, coreRunning: false, DateTime.Now);

        await changed.Should().BeFalse();
        await tracker.Current.Should().BeEqualTo(EConnectionFault.None);
    }

    [Test]
    public async Task Tracker_SuccessfulAvailability_ClearsFaultAndHistory()
    {
        var tracker = new ConnectionFaultTracker();
        var now = new DateTime(2025, 3, 14, 21, 0, 0);
        tracker.OnCoreLine(TimeoutLine, now);
        tracker.OnCoreLine(TimeoutLine, now.AddSeconds(1));
        tracker.OnCoreLine(TimeoutLine, now.AddSeconds(2));

        var changed = tracker.OnAvailability(success: true, coreRunning: true, now.AddSeconds(3));
        tracker.OnCoreLine(TimeoutLine, now.AddSeconds(4));

        await changed.Should().BeTrue();
        await tracker.Current.Should().BeEqualTo(EConnectionFault.None);
    }

    [Test]
    public async Task Tracker_Reset_ClearsFault()
    {
        var tracker = new ConnectionFaultTracker();
        tracker.OnCoreLine(PortBusyLine, DateTime.Now);

        var changed = tracker.Reset();

        await changed.Should().BeTrue();
        await tracker.Current.Should().BeEqualTo(EConnectionFault.None);
    }

    [Test]
    public async Task EveryFault_HasTitleAndHint()
    {
        foreach (var fault in Enum.GetValues<EConnectionFault>())
        {
            var expectText = fault != EConnectionFault.None;
            await ConnectionFaultViewModel.GetTitle(fault).IsNotEmpty().Should().BeEqualTo(expectText).Because($"title of {fault}");
            await ConnectionFaultViewModel.GetHint(fault).IsNotEmpty().Should().BeEqualTo(expectText).Because($"hint of {fault}");
        }
    }

    private const string TimeoutLine =
        "2025/03/14 21:07:12 [Warning] [1] app/proxyman/outbound: failed to process outbound traffic > proxy/vless/outbound: failed to find an available destination > common/retry: [dial tcp 203.0.113.10:443: i/o timeout] > common/retry: all retry attempts failed";

    private const string PortBusyLine =
        "FATAL[0000] start service: start inbound/mixed[mixed-in]: listen tcp 127.0.0.1:10808: bind: address already in use";

    private const string RealityLine =
        "2025/03/14 21:07:12 [Warning] [4] transport/internet/reality: REALITY: received real certificate (potential MITM or redirection)";
}
