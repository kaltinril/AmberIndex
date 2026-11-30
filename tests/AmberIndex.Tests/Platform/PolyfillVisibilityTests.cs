using System;
using System.Reflection;
using Shouldly;
using Xunit;

namespace AmberIndex.Tests.Platform;

/// <summary>
/// The netstandard2.0 core compiles internal copies of BCL types it needs but netstandard2.0 lacks
/// (src/AmberIndex/Polyfills, T01.4.4). They must stay internal, so a consumer that also defines or
/// references the real type never sees two, and they must not exist at all in the net10.0 build,
/// where the BCL has them.
/// </summary>
public sealed class PolyfillVisibilityTests
{
    private static readonly Assembly Core = typeof(AmberIndexInfo).Assembly;

    public static TheoryData<string> PolyfillTypeNames =>
    [
        "System.Diagnostics.CodeAnalysis.AllowNullAttribute",
        "System.Diagnostics.CodeAnalysis.DisallowNullAttribute",
        "System.Diagnostics.CodeAnalysis.MaybeNullAttribute",
        "System.Diagnostics.CodeAnalysis.NotNullAttribute",
        "System.Diagnostics.CodeAnalysis.MaybeNullWhenAttribute",
        "System.Diagnostics.CodeAnalysis.NotNullWhenAttribute",
        "System.Diagnostics.CodeAnalysis.NotNullIfNotNullAttribute",
        "System.Diagnostics.CodeAnalysis.MemberNotNullAttribute",
        "System.Diagnostics.CodeAnalysis.MemberNotNullWhenAttribute",
        "System.Diagnostics.CodeAnalysis.DoesNotReturnAttribute",
        "System.Diagnostics.CodeAnalysis.DoesNotReturnIfAttribute",
        "System.Runtime.CompilerServices.IsExternalInit",
        "System.Runtime.CompilerServices.CallerArgumentExpressionAttribute",
        "System.Runtime.Versioning.OSPlatformAttribute",
        "System.Runtime.Versioning.SupportedOSPlatformAttribute",
        "System.Runtime.Versioning.UnsupportedOSPlatformAttribute",
        "System.HashCode",
        "System.ArgumentValidationPolyfills",
    ];

    [Fact]
    public void Core_exports_only_types_in_the_AmberIndex_namespace()
    {
        foreach (var type in Core.GetExportedTypes())
        {
            var ns = type.Namespace ?? string.Empty;
            (ns == "AmberIndex" || ns.StartsWith("AmberIndex.", StringComparison.Ordinal))
                .ShouldBeTrue($"{type.FullName} is public but outside the AmberIndex namespace.");
        }
    }

#if NET48
    [Theory]
    [MemberData(nameof(PolyfillTypeNames))]
    public void Netstandard2_0_core_defines_the_polyfill_as_internal(string fullName)
    {
        var type = Core.GetType(fullName, throwOnError: false);

        type.ShouldNotBeNull($"the netstandard2.0 core should define {fullName}");
        type.IsNotPublic.ShouldBeTrue($"{fullName} must be internal");
        type.IsVisible.ShouldBeFalse();
    }
#elif NET10_0
    [Theory]
    [MemberData(nameof(PolyfillTypeNames))]
    public void Net10_0_core_defines_no_polyfill(string fullName)
    {
        Core.GetType(fullName, throwOnError: false).ShouldBeNull($"{fullName} is in the net10.0 BCL; the core must not redefine it");
    }
#else
#error Add the expected polyfill set for this test target.
#endif
}
