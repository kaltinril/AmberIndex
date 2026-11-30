using Shouldly;
using Xunit;

namespace AmberIndex.Tests.Platform;

// Throwaway (T16.1.1): proves CI runs Integration-tagged tests. Never merge.
public sealed class CiGateProbeTests
{
    [Fact]
    [Trait("Category", "Integration")]
    public void Deliberately_failing_integration_test()
    {
        1.ShouldBe(2);
    }
}
