namespace ServiceLib.ViewModels;

/// <summary>
/// UI mirror of <see cref="ConnectionFaultManager"/>: what went wrong with the connection and
/// what the user can do about it.
/// </summary>
public partial class ConnectionFaultViewModel : MyReactiveObject
{
    private static readonly Lazy<ConnectionFaultViewModel> _instance = new(() => new());
    public static ConnectionFaultViewModel Instance => _instance.Value;

    [Reactive]
    public partial EConnectionFault CurrentFault { get; set; }

    [Reactive]
    public partial string FaultTitle { get; set; }

    [Reactive]
    public partial string FaultHint { get; set; }

    [Reactive]
    public partial bool HasFault { get; set; }

    public ConnectionFaultViewModel()
    {
        FaultTitle = string.Empty;
        FaultHint = string.Empty;
        Apply(ConnectionFaultManager.Instance.CurrentFault);

        ConnectionFaultManager.Instance.FaultChanged
            .AsObservable()
            .ObserveOn(RxSchedulers.MainThreadScheduler)
            .Subscribe(fault => Apply(fault));
    }

    internal void Apply(EConnectionFault fault)
    {
        CurrentFault = fault;
        FaultTitle = GetTitle(fault);
        FaultHint = GetHint(fault);
        HasFault = fault != EConnectionFault.None;
    }

    public static string GetTitle(EConnectionFault fault)
    {
        return fault switch
        {
            EConnectionFault.Timeout => ResUI.ConnFaultTimeoutTitle,
            EConnectionFault.Refused => ResUI.ConnFaultRefusedTitle,
            EConnectionFault.Reset => ResUI.ConnFaultResetTitle,
            EConnectionFault.DnsFailed => ResUI.ConnFaultDnsFailedTitle,
            EConnectionFault.TlsHandshake => ResUI.ConnFaultTlsHandshakeTitle,
            EConnectionFault.RealityFailed => ResUI.ConnFaultRealityFailedTitle,
            EConnectionFault.CertificateInvalid => ResUI.ConnFaultCertificateInvalidTitle,
            EConnectionFault.AuthFailed => ResUI.ConnFaultAuthFailedTitle,
            EConnectionFault.TransportNotFound => ResUI.ConnFaultTransportNotFoundTitle,
            EConnectionFault.PortBusy => ResUI.ConnFaultPortBusyTitle,
            EConnectionFault.ConfigInvalid => ResUI.ConnFaultConfigInvalidTitle,
            EConnectionFault.NoTrafficAfterConnect => ResUI.ConnFaultNoTrafficTitle,
            _ => string.Empty,
        };
    }

    public static string GetHint(EConnectionFault fault)
    {
        return fault switch
        {
            EConnectionFault.Timeout => ResUI.ConnFaultTimeoutHint,
            EConnectionFault.Refused => ResUI.ConnFaultRefusedHint,
            EConnectionFault.Reset => ResUI.ConnFaultResetHint,
            EConnectionFault.DnsFailed => ResUI.ConnFaultDnsFailedHint,
            EConnectionFault.TlsHandshake => ResUI.ConnFaultTlsHandshakeHint,
            EConnectionFault.RealityFailed => ResUI.ConnFaultRealityFailedHint,
            EConnectionFault.CertificateInvalid => ResUI.ConnFaultCertificateInvalidHint,
            EConnectionFault.AuthFailed => ResUI.ConnFaultAuthFailedHint,
            EConnectionFault.TransportNotFound => ResUI.ConnFaultTransportNotFoundHint,
            EConnectionFault.PortBusy => ResUI.ConnFaultPortBusyHint,
            EConnectionFault.ConfigInvalid => ResUI.ConnFaultConfigInvalidHint,
            EConnectionFault.NoTrafficAfterConnect => ResUI.ConnFaultNoTrafficHint,
            _ => string.Empty,
        };
    }
}
