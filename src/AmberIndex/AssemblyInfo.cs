using System.Runtime.CompilerServices;

// Tests and benchmarks use internals (kept source bytes, the number code) that have no public accessor; the editor's
// watcher tests wait on the file watcher's flag signal.
[assembly: InternalsVisibleTo("AmberIndex.Tests")]
[assembly: InternalsVisibleTo("AmberIndex.Editor.Core.Tests")]
[assembly: InternalsVisibleTo("AmberIndex.Benchmarks")]
[assembly: InternalsVisibleTo("AmberIndex.WasmBenchmarks")]
