namespace AmberIndex;

/// <summary>How serious a <see cref="TokenError"/> is.</summary>
public enum TokenErrorSeverity
{
    /// <summary>The content is wrong; the affected document or token cannot be used as written.</summary>
    Error,

    /// <summary>The content is usable but questionable; it never blocks loading or resolution.</summary>
    Warning,
}
