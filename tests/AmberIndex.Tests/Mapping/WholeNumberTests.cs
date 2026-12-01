using System.Globalization;
using System.Text;
using AmberIndex.Mapping;
using Shouldly;
using Xunit;

namespace AmberIndex.Tests.Mapping;

/// <summary>
/// The exact integer a number token's text names, which <see cref="TokenMappingCollector.ReadInt64"/> and
/// <see cref="TokenMappingCollector.ReadUInt64"/> read: every digit, never through a double; a fraction or more than 64
/// bits is no whole number; work is linear in the text whatever its exponent.
/// </summary>
public sealed class WholeNumberTests
{
    [Theory]
    [InlineData("0", false, "0")]
    [InlineData("-0", true, "0")]
    [InlineData("0.000e99999", false, "0")]
    [InlineData("9007199254740993", false, "9007199254740993")]
    [InlineData("-9223372036854775808", true, "9223372036854775808")]
    [InlineData("18446744073709551615", false, "18446744073709551615")]
    [InlineData("1.8446744073709551615E19", false, "18446744073709551615")]
    [InlineData("1250e-1", false, "125")]
    [InlineData("12.50e+1", false, "125")]
    public void A_whole_number_reads_exactly(string text, bool negative, string magnitude)
    {
        TokenMappingCollector.WholeNumber(Encoding.UTF8.GetBytes(text), out var sign, out var value).ShouldBeTrue();

        (sign, value.ToString(CultureInfo.InvariantCulture)).ShouldBe((negative, magnitude));
    }

    [Theory]
    [InlineData("1.5")]
    [InlineData("1e-1")]
    [InlineData("18446744073709551616")]
    [InlineData("1e20")]
    [InlineData("1e1000000000000000000000")]
    [InlineData("1e-1000000000000000000000")]
    public void A_fraction_or_more_than_64_bits_is_no_whole_number(string text)
    {
        TokenMappingCollector.WholeNumber(Encoding.UTF8.GetBytes(text), out _, out _).ShouldBeFalse();
    }

    // Leading and trailing zeros a million digits long cancel against the exponent, read in one pass.
    [Fact]
    public void Long_runs_of_zeros_are_read_against_the_exponent()
    {
        var zeros = new string('0', 1_000_000);
        TokenMappingCollector.WholeNumber(Encoding.UTF8.GetBytes("1" + zeros + "e-1000000"), out _, out var one).ShouldBeTrue();
        one.ShouldBe(1UL);
        TokenMappingCollector.WholeNumber(Encoding.UTF8.GetBytes("0." + zeros + "7e1000001"), out _, out var seven).ShouldBeTrue();
        seven.ShouldBe(7UL);
        TokenMappingCollector.WholeNumber(Encoding.UTF8.GetBytes("1" + zeros), out _, out _).ShouldBeFalse();
    }
}
