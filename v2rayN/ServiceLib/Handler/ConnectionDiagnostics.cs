namespace ServiceLib.Handler;

/// <summary>
/// Turns raw Xray-core / sing-box output lines into a human-level <see cref="EConnectionFault"/>.
/// Pure and stateless: aggregation over time lives in <see cref="ConnectionFaultTracker"/>.
/// </summary>
public static class ConnectionDiagnostics
{
    private const RegexOptions Options = RegexOptions.IgnoreCase | RegexOptions.CultureInvariant | RegexOptions.Compiled;

    // Errors between two local sockets are about the local client (a browser closing a tab, a
    // TUN helper dialing the main core), not about the remote server: never classify them.
    private static readonly Regex LoopbackPairRegex = new(
        @"(?:127\.\d{1,3}\.\d{1,3}\.\d{1,3}|\[::1\]|localhost):\d+\s*->\s*(?:127\.\d{1,3}\.\d{1,3}\.\d{1,3}|\[::1\]|localhost):\d+",
        Options);

    private static readonly Regex LoopbackDialRegex = new(
        @"\bdial (?:tcp|udp)[46]? (?:127\.\d{1,3}\.\d{1,3}\.\d{1,3}|\[::1\]|localhost):\d+",
        Options);

    // Failures of the direct/block outbounds concern the destination site, not the proxy server.
    private static readonly Regex DirectOutboundRegex = new(
        @"proxy/freedom|proxy/blackhole|outbound/direct|outbound/block|using outbound/direct",
        Options);

    // A line that reports that the core could not start at all. Field paths inside such a line
    // ("outbounds[0].tls: ...") must not be mistaken for runtime handshake errors.
    private static readonly Regex StartupFailureRegex = new(
        @"^\s*(?:fatal\[|panic: )|failed to start|failed to load config|decode config",
        Options);

    // Runtime causes that are still meaningful inside a startup failure line.
    private static readonly EConnectionFault[] StartupSpecificFaults =
    [
        EConnectionFault.PortBusy,
        EConnectionFault.RealityFailed,
        EConnectionFault.AuthFailed,
    ];

    // Order matters: the first matching rule wins, so specific causes come before generic ones
    // (e.g. "address already in use" inside a "Failed to start" line is a busy port, a REALITY
    // complaint inside a config error is a REALITY problem, a DNS "i/o timeout" is DNS).
    private static readonly (EConnectionFault Fault, Regex Pattern)[] Rules =
    [
        (EConnectionFault.PortBusy, new Regex(
            @"address already in use"
            + @"|only one usage of each socket address"
            + @"|bind: an attempt was made to access a socket in a way forbidden",
            Options)),

        (EConnectionFault.RealityFailed, new Regex(
            @"reality: processed invalid connection"
            + @"|reality: received real certificate"
            + @"|potential mitm or redirection"
            + @"|reality verification failed"
            + @"|(?:invalid|empty|bad|wrong|illegal)\W{0,3}(?:publicKey|public_key|shortIds?|short_id)\b"
            + @"|\breality\b[^>\]\n]*?\b(?:verif\w*|public\s*key|publickey|public_key|short\s*id|shortid|short_id|mismatch)",
            Options)),

        (EConnectionFault.CertificateInvalid, new Regex(
            @"\bx509:"
            + @"|tls: failed to verify certificate"
            + @"|certificate_verify_failed"
            + @"|certificate (?:signed by unknown authority|has expired|is not (?:yet )?valid|is valid for)",
            Options)),

        (EConnectionFault.DnsFailed, new Regex(
            @"no such host"
            + @"|server misbehaving"
            + @"|\blookup [^\s:]+(?: on \S+)?: "
            + @"|failed to (?:resolve|lookup)\b"
            + @"|\bdns\b[^>\n]*?\b(?:exchange failed|lookup failed|query failed|no answer|failed to (?:retrieve|query))",
            Options)),

        // Auth before transport: Hysteria2 reports a bad password as "authentication failed, status code: 404".
        (EConnectionFault.AuthFailed, new Regex(
            @"invalid request user id"
            + @"|\binvalid user\b"
            + @"|\bunknown user\b"
            + @"|\buser not found\b"
            + @"|\bauth(?:entication)? failed"
            + @"|failed to authenticate"
            + @"|(?:invalid|wrong|incorrect) password"
            + @"|cipher: message authentication failed"
            + @"|(?:unsupported|unknown|invalid) (?:shadowsocks )?(?:cipher|method)\b",
            Options)),

        (EConnectionFault.TransportNotFound, new Regex(
            @"websocket: bad handshake"
            + @"|unexpected (?:http )?status(?: code)?:?\s*40[34]\b"
            + @"|bad status(?: code)?:?\s*40[34]\b"
            + @"|status code[^0-9\n]{0,40}\b40[34]\b"
            + @"|\b404 not found\b"
            + @"|code = unimplemented",
            Options)),

        (EConnectionFault.TlsHandshake, new Regex(
            @"handshake failure"
            + @"|tls handshake (?:timeout|failed|error)"
            + @"|failed to (?:perform )?(?:u?tls )?handshake"
            + @"|first record does not look like a tls handshake"
            + @"|remote error: tls:"
            + @"|(?<![/.\w])tls: ",
            Options)),

        (EConnectionFault.Reset, new Regex(
            @"connection reset"
            + @"|forcibly closed by the remote host"
            + @"|\beconnreset\b",
            Options)),

        (EConnectionFault.Refused, new Regex(
            @"connection refused"
            + @"|actively refused"
            + @"|\beconnrefused\b",
            Options)),

        (EConnectionFault.Timeout, new Regex(
            @"i/o timeout"
            + @"|connection timed out"
            + @"|operation timed out"
            + @"|did not properly respond after a period of time"
            + @"|context deadline exceeded"
            + @"|no route to host"
            + @"|network is unreachable",
            Options)),

        (EConnectionFault.ConfigInvalid, new Regex(
            @"failed to start"
            + @"|failed to load config"
            + @"|failed to (?:parse|read|build|decode) (?:json )?config"
            + @"|\binfra/conf: "
            + @"|^\s*fatal\["
            + @"|decode config"
            + @"|json: cannot unmarshal"
            + @"|unexpected end of json input"
            + @"|unknown field "
            + @"|initialize (?:inbound|outbound|endpoint)\["
            + @"|^\s*panic: ",
            Options)),
    ];

    /// <summary>
    /// Classifies one line of core output. Returns <see cref="EConnectionFault.None"/> for anything
    /// that is not a recognised failure of the proxied connection.
    /// </summary>
    public static EConnectionFault ClassifyLine(string? line)
    {
        if (line.IsNullOrEmpty())
        {
            return EConnectionFault.None;
        }

        var text = line.Trim();
        if (text.Length == 0
            || LoopbackPairRegex.IsMatch(text)
            || LoopbackDialRegex.IsMatch(text)
            || DirectOutboundRegex.IsMatch(text))
        {
            return EConnectionFault.None;
        }

        var isStartupFailure = StartupFailureRegex.IsMatch(text);
        foreach (var (fault, pattern) in Rules)
        {
            if (isStartupFailure && !StartupSpecificFaults.Contains(fault))
            {
                continue;
            }
            if (pattern.IsMatch(text))
            {
                return fault;
            }
        }
        return isStartupFailure ? EConnectionFault.ConfigInvalid : EConnectionFault.None;
    }

    /// <summary>
    /// Faults that are certain from a single line: the core cannot work at all, so there is no
    /// need to wait for repetitions before telling the user.
    /// </summary>
    public static bool IsImmediate(EConnectionFault fault)
    {
        return fault is EConnectionFault.PortBusy or EConnectionFault.ConfigInvalid;
    }

    /// <summary>
    /// How many lines of the same fault must arrive within <see cref="ConnectionFaultTracker.Window"/>
    /// before it is shown. Network symptoms (timeouts, resets) also happen sporadically on healthy
    /// servers, so they need more evidence than deterministic misconfigurations.
    /// </summary>
    public static int GetThreshold(EConnectionFault fault)
    {
        return fault switch
        {
            EConnectionFault.None => int.MaxValue,
            EConnectionFault.PortBusy or EConnectionFault.ConfigInvalid => 1,
            EConnectionFault.Timeout or EConnectionFault.Refused or EConnectionFault.Reset or EConnectionFault.DnsFailed => 3,
            _ => 2,
        };
    }
}
