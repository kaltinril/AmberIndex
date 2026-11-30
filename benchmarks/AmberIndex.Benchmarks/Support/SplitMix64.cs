namespace AmberIndex.Benchmarks.Support;

/// <summary>
/// A fixed-algorithm generator, so every target sees the same sequence for a seed (System.Random gives no such
/// promise). The same algorithm as the test project's generator (project_decisions.md, seeded randomized tests).
/// </summary>
internal sealed class SplitMix64
{
    private ulong _state;

    public SplitMix64(ulong seed) => _state = seed;

    public ulong NextUInt64()
    {
        unchecked
        {
            var z = _state += 0x9E3779B97F4A7C15UL;
            z = (z ^ (z >> 30)) * 0xBF58476D1CE4E5B9UL;
            z = (z ^ (z >> 27)) * 0x94D049BB133111EBUL;
            return z ^ (z >> 31);
        }
    }

    public int Next(int exclusiveMax) => (int)(NextUInt64() % (ulong)exclusiveMax);
}
