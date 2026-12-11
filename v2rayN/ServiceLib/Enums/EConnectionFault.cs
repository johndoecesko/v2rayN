namespace ServiceLib.Enums;

/// <summary>
/// Human-level cause of a broken connection, derived from core output and availability checks.
/// </summary>
public enum EConnectionFault
{
    None,

    /// <summary>The server does not answer at all (typically its IP is blocked).</summary>
    Timeout,

    /// <summary>The server host actively refused the TCP connection (nothing listens on the port).</summary>
    Refused,

    /// <summary>The connection was torn down mid-flight (typically DPI).</summary>
    Reset,

    /// <summary>A domain name (usually the server address) could not be resolved.</summary>
    DnsFailed,

    /// <summary>TLS handshake with the server failed.</summary>
    TlsHandshake,

    /// <summary>REALITY handshake failed: wrong publicKey/shortId/SNI, or the connection is intercepted.</summary>
    RealityFailed,

    /// <summary>The server certificate is not trusted, expired or issued for another name.</summary>
    CertificateInvalid,

    /// <summary>Credentials were rejected: VLESS/VMess UUID, Trojan password, Shadowsocks method or password.</summary>
    AuthFailed,

    /// <summary>The ws/xhttp/grpc path or host is wrong (HTTP 404 from the server).</summary>
    TransportNotFound,

    /// <summary>A local inbound port is already taken by another program.</summary>
    PortBusy,

    /// <summary>The core failed to start or to parse its configuration.</summary>
    ConfigInvalid,

    /// <summary>The core is running, but no traffic passes through it.</summary>
    NoTrafficAfterConnect,
}
