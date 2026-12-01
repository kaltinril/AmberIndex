using System.Runtime.CompilerServices;

// Tests and benchmarks use internals (kept source bytes, the number code) that have no public accessor.
[assembly: InternalsVisibleTo("AmberIndex.Tests")]
[assembly: InternalsVisibleTo("AmberIndex.Benchmarks")]
[assembly: InternalsVisibleTo("AmberIndex.WasmBenchmarks")]
