using BenchmarkDotNet.Running;

namespace AmberIndex.Benchmarks;

// Benchmark classes are public and unsealed: BenchmarkDotNet's generated runner derives from each one.
internal static class Program
{
    private static void Main(string[] args) => BenchmarkSwitcher.FromAssembly(typeof(Program).Assembly).Run(args);
}
