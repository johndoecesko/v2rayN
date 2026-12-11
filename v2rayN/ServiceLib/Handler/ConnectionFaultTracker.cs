namespace ServiceLib.Handler;

/// <summary>
/// Aggregates classified core output and availability results into one current fault.
/// Not thread-safe and clock-free (callers pass the time) so it can be unit-tested;
/// <see cref="ConnectionFaultManager"/> wraps it with a lock.
/// </summary>
public sealed class ConnectionFaultTracker
{
    /// <summary>Sliding window in which repeated lines of one fault are counted.</summary>
    public static readonly TimeSpan Window = TimeSpan.FromSeconds(20);

    /// <summary>How long a classified line stays usable to explain a failed availability check.</summary>
    public static readonly TimeSpan CandidateLifetime = TimeSpan.FromSeconds(60);

    private readonly Dictionary<EConnectionFault, Queue<DateTime>> _hits = new();
    private EConnectionFault _candidate = EConnectionFault.None;
    private DateTime _candidateAt = DateTime.MinValue;

    public EConnectionFault Current { get; private set; } = EConnectionFault.None;

    /// <summary>Feeds one line of core output. Returns true when <see cref="Current"/> changed.</summary>
    public bool OnCoreLine(string? line, DateTime now)
    {
        var fault = ConnectionDiagnostics.ClassifyLine(line);
        if (fault == EConnectionFault.None)
        {
            return false;
        }

        _candidate = fault;
        _candidateAt = now;

        if (!_hits.TryGetValue(fault, out var hits))
        {
            hits = new Queue<DateTime>();
            _hits[fault] = hits;
        }
        hits.Enqueue(now);
        while (hits.Count > 0 && now - hits.Peek() > Window)
        {
            hits.Dequeue();
        }

        if (hits.Count < ConnectionDiagnostics.GetThreshold(fault))
        {
            return false;
        }
        return Set(fault);
    }

    /// <summary>
    /// Feeds the result of an availability (real ping through the local proxy) check.
    /// A success clears everything; a failure while the core runs is explained by the most recent
    /// classified line if there is a fresh one, otherwise reported as "no traffic".
    /// </summary>
    public bool OnAvailability(bool success, bool coreRunning, DateTime now)
    {
        if (success)
        {
            return Reset();
        }
        if (!coreRunning)
        {
            return false;
        }

        if (_candidate != EConnectionFault.None && now - _candidateAt <= CandidateLifetime)
        {
            return Set(_candidate);
        }
        return Current == EConnectionFault.None && Set(EConnectionFault.NoTrafficAfterConnect);
    }

    /// <summary>The core process could not be started (or its config could not be generated).</summary>
    public bool OnCoreStartFailed()
    {
        return Set(EConnectionFault.ConfigInvalid);
    }

    /// <summary>Forgets everything, e.g. when the core is restarted.</summary>
    public bool Reset()
    {
        _hits.Clear();
        _candidate = EConnectionFault.None;
        _candidateAt = DateTime.MinValue;
        if (Current == EConnectionFault.None)
        {
            return false;
        }
        Current = EConnectionFault.None;
        return true;
    }

    private bool Set(EConnectionFault fault)
    {
        if (Current == fault)
        {
            return false;
        }

        // Generic outcomes never hide a specific diagnosis that is already shown: a busy port
        // also makes the core "fail to start", and a REALITY error also means "no traffic".
        var isGeneric = fault is EConnectionFault.ConfigInvalid or EConnectionFault.NoTrafficAfterConnect;
        var currentIsGeneric = Current is EConnectionFault.None or EConnectionFault.ConfigInvalid or EConnectionFault.NoTrafficAfterConnect;
        if (isGeneric && !currentIsGeneric)
        {
            return false;
        }

        Current = fault;
        return true;
    }
}
