namespace LivePreview;

internal enum HoverAction { None, Prepare, Load, Hide }

/// <summary>Idle → Waiting → Open transitions. Time is passed in, which keeps this testable.</summary>
internal sealed class HoverState(int openDelayMs, int switchDelayMs)
{
    private string? _candidate;
    private long _since;

    /// <summary>The video that is loading or playing.</summary>
    public string? Active { get; private set; }

    public bool IsIdle => _candidate is null && Active is null;

    /// <summary>Reports the video under the cursor, or null if there is none.</summary>
    public HoverAction Update(string? path, long now)
    {
        if (path is null) return Reset();
        if (path == Active) { _candidate = null; return HoverAction.None; }
        if (path != _candidate)
        {
            _candidate = path;
            _since = now;
            return Active is null ? HoverAction.Prepare : HoverAction.None;
        }
        return HoverAction.None;
    }

    /// <summary>Returns Load once the delay has passed; the file to load becomes Active.</summary>
    public HoverAction Tick(long now)
    {
        if (_candidate is null || now - _since < (Active is null ? openDelayMs : switchDelayMs)) return HoverAction.None;
        Active = _candidate;
        _candidate = null;
        return HoverAction.Load;
    }

    public HoverAction Reset()
    {
        bool wasActive = Active is not null;
        _candidate = Active = null;
        return wasActive ? HoverAction.Hide : HoverAction.None;
    }
}
