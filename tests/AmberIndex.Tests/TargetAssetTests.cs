using System;
using System.Reflection;
using System.Runtime.Versioning;
using Shouldly;
using Xunit;

namespace AmberIndex.Tests;

/// <summary>
/// Pins which build of the core, and on net48 of System.Text.Json and its dependencies, each test target
/// loads. The net48 host exists to run the netstandard2.0 assets Unity runs (project_decisions.md,
/// Platforms and targets); if asset selection ever hands it a different build, every net48 result stops
/// saying anything about netstandard2.0.
/// </summary>
public sealed class TargetAssetTests
{
    private const string NetStandard20 = ".NETStandard,Version=v2.0";

#if NET48
    private const string ExpectedCoreFramework = NetStandard20;
#elif NET10_0
    private const string ExpectedCoreFramework = ".NETCoreApp,Version=v10.0";
#else
#error Add the expected core asset for this test target.
#endif

    [Fact]
    public void Test_target_loads_the_matching_core_asset()
    {
        TargetFrameworkOf(typeof(TokenDocument)).ShouldBe(ExpectedCoreFramework);
    }

#if NET48
    // NuGet would pick each package's lib/net462 build for a net48 process; the test project swaps in
    // lib/netstandard2.0 (AmberIndex.Tests.csproj, AmberIndexUseNetStandardAssets).
    [Fact]
    public void Net_framework_host_loads_the_netstandard2_0_build_of_system_text_json()
    {
        TargetFrameworkOf(typeof(System.Text.Json.Utf8JsonReader)).ShouldBe(NetStandard20);
    }

    // net8.0 and net9.0 consumers get the core's netstandard2.0 asset and its System.Text.Json dependency, and 11.0.0
    // warns on both (project_decisions.md, Accepted by default (2026-11-30)); the host runs the 10.0 package they get.
    [Fact]
    public void Net_framework_host_runs_system_text_json_10_0()
    {
        typeof(System.Text.Json.Utf8JsonReader).Assembly.GetName().Version!.ToString(2).ShouldBe("10.0");
    }

    // Keep this list in sync with AmberIndexNetStandardAssetPackage in AmberIndex.Tests.csproj.
    // A netstandard2.0 build references netstandard.dll and a .NET Framework build references mscorlib.
    // Unlike TargetFrameworkAttribute, which System.Runtime.CompilerServices.Unsafe (written in IL) lacks,
    // every build carries that reference.
    [Theory]
    [InlineData(typeof(System.Text.Json.Utf8JsonReader), "System.Text.Json")]
    [InlineData(typeof(System.Text.Encodings.Web.JavaScriptEncoder), "System.Text.Encodings.Web")]
    [InlineData(typeof(System.IO.Pipelines.PipeReader), "System.IO.Pipelines")]
    [InlineData(typeof(IAsyncDisposable), "Microsoft.Bcl.AsyncInterfaces")]
    [InlineData(typeof(Span<byte>), "System.Memory")]
    [InlineData(typeof(System.Buffers.ArrayPool<byte>), "System.Buffers")]
    [InlineData(typeof(System.Numerics.Vector<float>), "System.Numerics.Vectors")]
    [InlineData(typeof(System.Runtime.CompilerServices.Unsafe), "System.Runtime.CompilerServices.Unsafe")]
    [InlineData(typeof(System.Threading.Tasks.ValueTask), "System.Threading.Tasks.Extensions")]
    public void Net_framework_host_loads_netstandard2_0_builds_of_the_system_text_json_closure(Type type, string expectedAssembly)
    {
        type.Assembly.GetName().Name.ShouldBe(expectedAssembly);

        var references = ReferencedAssemblyNames(type);
        references.ShouldContain("netstandard");
        references.ShouldNotContain("mscorlib");
    }

    private static string?[] ReferencedAssemblyNames(Type type) =>
        Array.ConvertAll(type.Assembly.GetReferencedAssemblies(), reference => reference.Name);
#endif

    private static string? TargetFrameworkOf(Type type) =>
        type.Assembly.GetCustomAttribute<TargetFrameworkAttribute>()?.FrameworkName;
}
