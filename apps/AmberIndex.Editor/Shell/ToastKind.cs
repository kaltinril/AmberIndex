namespace AmberIndex.Editor.Shell;

/// <summary>What a toast reports, which sets its icon, color and how long it stays.</summary>
public enum ToastKind
{
    /// <summary>A neutral notice.</summary>
    Info,

    /// <summary>Something finished (a save).</summary>
    Success,

    /// <summary>Something needs a look.</summary>
    Warning,

    /// <summary>Something failed.</summary>
    Error,
}
