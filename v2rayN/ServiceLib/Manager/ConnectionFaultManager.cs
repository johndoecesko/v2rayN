namespace ServiceLib.Manager;

/// <summary>
/// Process-wide connection fault state. Core output of the running (non speed-test) cores and
/// the results of availability checks are fed here; <see cref="FaultChanged"/> fires on changes.
/// </summary>
public sealed class ConnectionFaultManager
{
    private static readonly Lazy<ConnectionFaultManager> _instance = new(() => new());
    public static ConnectionFaultManager Instance => _instance.Value;

    private static readonly char[] LineSeparators = ['\r', '\n'];

    private readonly Lock _lock = new();
    private readonly ConnectionFaultTracker _tracker = new();

    public EventChannel<EConnectionFault> FaultChanged { get; } = new();

    public EConnectionFault CurrentFault
    {
        get
        {
            lock (_lock)
            {
                return _tracker.Current;
            }
        }
    }

    /// <summary>Feeds raw core output; may contain several lines.</summary>
    public void ReportCoreOutput(string? text)
    {
        if (text.IsNullOrEmpty())
        {
            return;
        }

        foreach (var line in text.Split(LineSeparators, StringSplitOptions.RemoveEmptyEntries))
        {
            Update(t => t.OnCoreLine(line, DateTime.Now));
        }
    }

    public void ReportAvailability(bool success)
    {
        var coreRunning = CoreManager.Instance.IsCoreRunning;
        Update(t => t.OnAvailability(success, coreRunning, DateTime.Now));
    }

    public void ReportCoreStartFailed()
    {
        Update(t => t.OnCoreStartFailed());
    }

    public void Reset()
    {
        Update(t => t.Reset());
    }

    private void Update(Func<ConnectionFaultTracker, bool> action)
    {
        EConnectionFault current;
        lock (_lock)
        {
            if (!action(_tracker))
            {
                return;
            }
            current = _tracker.Current;
        }
        FaultChanged.Publish(current);
    }
}
