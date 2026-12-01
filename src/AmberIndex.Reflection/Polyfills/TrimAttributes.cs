// The trimming and AOT annotations (.NET 5 and .NET 7) for the netstandard2.0 build, internal and in the BCL namespace:
// the trim analyzer and ILLink match them by name, so a trimming or Native AOT consumer that binds this asset still gets
// IL2026 and IL3050 at each call. No runtime behavior.
#if !NET

namespace System.Diagnostics.CodeAnalysis;

/// <summary>Indicates that the member needs code that trimming may remove.</summary>
[AttributeUsage(AttributeTargets.Method | AttributeTargets.Constructor | AttributeTargets.Class, Inherited = false)]
internal sealed class RequiresUnreferencedCodeAttribute : Attribute
{
    /// <summary>Initializes the attribute with the message for the diagnostic.</summary>
    public RequiresUnreferencedCodeAttribute(string message) => Message = message;

    /// <summary>Gets the message reported with the diagnostic.</summary>
    public string Message { get; }

    /// <summary>Gets or sets a link with more information.</summary>
    public string? Url { get; set; }
}

/// <summary>Indicates that the member needs code generated at run time, which Native AOT does not have.</summary>
[AttributeUsage(AttributeTargets.Method | AttributeTargets.Constructor | AttributeTargets.Class, Inherited = false)]
internal sealed class RequiresDynamicCodeAttribute : Attribute
{
    /// <summary>Initializes the attribute with the message for the diagnostic.</summary>
    public RequiresDynamicCodeAttribute(string message) => Message = message;

    /// <summary>Gets the message reported with the diagnostic.</summary>
    public string Message { get; }

    /// <summary>Gets or sets a link with more information.</summary>
    public string? Url { get; set; }
}

#endif
