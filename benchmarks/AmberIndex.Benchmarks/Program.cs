using System;
using BenchmarkDotNet.Configs;
using BenchmarkDotNet.Environments;
using BenchmarkDotNet.Jobs;
using BenchmarkDotNet.Running;

namespace AmberIndex.Benchmarks;

// Benchmark classes are public and unsealed: BenchmarkDotNet's generated runner derives from each one.
internal static class Program
{
    private const string NativeAotSwitch = "--nativeaot";

    private static void Main(string[] args)
    {
        var switcher = BenchmarkSwitcher.FromAssembly(typeof(Program).Assembly);
        if (Array.IndexOf(args, NativeAotSwitch) < 0)
        {
            switcher.Run(args);
            return;
        }

        // T14.1.2: the same benchmarks compiled with Native AOT. BenchmarkDotNet generates and publishes its own runner
        // project inside this repository, so it inherits warnings as errors from Directory.Build.props, and its own
        // trim and single-file warnings (in BenchmarkDotNet and CommandLineParser, not AmberIndex) would stop the
        // build. AmberIndex's trim and AOT warnings are gated by the AOT smoke publish (.claude/skills/local-test/SKILL.md).
        var job = Job.ShortRun
            .WithRuntime(NativeAotRuntime.Net10_0)
            .WithArguments([new MsBuildArgument("/p:TreatWarningsAsErrors=false"), new MsBuildArgument("/p:MSBuildTreatWarningsAsErrors=false")]);
        switcher.Run(Array.FindAll(args, arg => arg != NativeAotSwitch), DefaultConfig.Instance.AddJob(job));
    }
}
