using Shouldly;
using Xunit;

namespace AmberIndex.Tests;

public sealed class ScaffoldSmokeTests
{
    [Fact]
    public void Placeholder_public_type_is_in_the_core_assembly()
    {
        typeof(AmberIndexInfo).Assembly.GetName().Name.ShouldBe("AmberIndex");
        AmberIndexInfo.PackageId.ShouldBe("DeliberatelyWrong");
    }
}
