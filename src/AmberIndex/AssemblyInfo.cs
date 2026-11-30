using System.Runtime.CompilerServices;

// Tests assert on the kept source bytes, which have no public accessor until saving exists.
[assembly: InternalsVisibleTo("AmberIndex.Tests")]
[assembly: InternalsVisibleTo("AmberIndex.Benchmarks")]
