namespace LivePreview;

internal enum HoverAction { None, Prepare, Load, Hide }

/// <summary>Boşta → Bekliyor → Açık geçişleri. Saat dışarıdan verilir, bu yüzden test edilebilir.</summary>
internal sealed class HoverState(int openDelayMs, int switchDelayMs)
{
    private string? _candidate;
    private long _since;

    /// <summary>Yüklenen veya oynayan video.</summary>
    public string? Active { get; private set; }

    public bool IsIdle => _candidate is null && Active is null;

    /// <summary>İmlecin altındaki videoyu bildirir; video yoksa null.</summary>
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

    /// <summary>Bekleme dolduysa Load döner; yüklenecek dosya Active olur.</summary>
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
