// T01.4.4 polyfill: the platform-compatibility attributes (.NET 5) for the netstandard2.0 build,
// internal and in the BCL namespace, as dotnet/runtime does for its own downlevel builds. They let
// TokenFileWatcher carry [UnsupportedOSPlatform("browser")] on every target; the platform analyzer
// (CA1416) matches them by name. No runtime behavior.
#if !NET

namespace System.Runtime.Versioning;

/// <summary>Base type for the attributes that name a platform.</summary>
internal abstract class OSPlatformAttribute : Attribute
{
    private protected OSPlatformAttribute(string platformName) => PlatformName = platformName;

    /// <summary>Gets the platform name, optionally with a version (for example <c>browser</c>).</summary>
    public string PlatformName { get; }
}

/// <summary>Records the platforms an API supports.</summary>
[AttributeUsage(
    AttributeTargets.Assembly | AttributeTargets.Class | AttributeTargets.Constructor | AttributeTargets.Enum |
    AttributeTargets.Event | AttributeTargets.Field | AttributeTargets.Interface | AttributeTargets.Method |
    AttributeTargets.Module | AttributeTargets.Property | AttributeTargets.Struct,
    AllowMultiple = true, Inherited = false)]
internal sealed class SupportedOSPlatformAttribute : OSPlatformAttribute
{
    /// <summary>Initializes the attribute for the named platform.</summary>
    public SupportedOSPlatformAttribute(string platformName)
        : base(platformName)
    {
    }
}

/// <summary>Records the platforms an API does not support.</summary>
[AttributeUsage(
    AttributeTargets.Assembly | AttributeTargets.Class | AttributeTargets.Constructor | AttributeTargets.Enum |
    AttributeTargets.Event | AttributeTargets.Field | AttributeTargets.Interface | AttributeTargets.Method |
    AttributeTargets.Module | AttributeTargets.Property | AttributeTargets.Struct,
    AllowMultiple = true, Inherited = false)]
internal sealed class UnsupportedOSPlatformAttribute : OSPlatformAttribute
{
    /// <summary>Initializes the attribute for the named platform.</summary>
    public UnsupportedOSPlatformAttribute(string platformName)
        : base(platformName)
    {
    }

    /// <summary>Initializes the attribute for the named platform with a message for the diagnostic.</summary>
    public UnsupportedOSPlatformAttribute(string platformName, string? message)
        : base(platformName)
    {
        Message = message;
    }

    /// <summary>Gets the message reported with the diagnostic, if any.</summary>
    public string? Message { get; }
}

#endif
