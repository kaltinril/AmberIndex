using AmberIndex.Reading;
using Shouldly;
using Xunit;

namespace AmberIndex.Tests.Reading;

/// <summary>
/// On net10.0 the runtime's <c>Utf8.IsValid</c> answers first and the byte walk only positions the error, so the two must
/// agree on every verdict: a walk that accepted what the runtime rejects would have nothing to report.
/// </summary>
public sealed class Utf8ValidatorTests
{
    [Fact]
    public void The_walk_agrees_with_the_runtime_on_every_two_byte_sequence()
    {
#if NET
        var bytes = new byte[2];
        var disagreements = 0;
        for (var first = 0; first < 256; first++)
        {
            for (var second = 0; second < 256; second++)
            {
                bytes[0] = (byte)first;
                bytes[1] = (byte)second;
                if ((Utf8Validator.Walk(bytes) < 0) != System.Text.Unicode.Utf8.IsValid(bytes))
                {
                    disagreements++;
                }
            }
        }

        disagreements.ShouldBe(0);
#else
        Assert.Skip("Utf8.IsValid does not exist on .NET Framework 4.8, where the walk is the only check; the net10.0 run checks this.");
#endif
    }

    // Each three and four byte lead with every second byte, then valid continuation bytes: the second byte is where the
    // overlong, surrogate and above-U+10FFFF limits apply.
    [Fact]
    public void The_walk_agrees_with_the_runtime_on_every_second_byte_after_a_multi_byte_lead()
    {
#if NET
        var disagreements = 0;
        for (var lead = 0xE0; lead <= 0xF4; lead++)
        {
            var bytes = new byte[lead >= 0xF0 ? 4 : 3];
            bytes[0] = (byte)lead;
            for (var k = 2; k < bytes.Length; k++)
            {
                bytes[k] = 0x80;
            }

            for (var second = 0; second < 256; second++)
            {
                bytes[1] = (byte)second;
                if ((Utf8Validator.Walk(bytes) < 0) != System.Text.Unicode.Utf8.IsValid(bytes))
                {
                    disagreements++;
                }
            }
        }

        disagreements.ShouldBe(0);
#else
        Assert.Skip("Utf8.IsValid does not exist on .NET Framework 4.8, where the walk is the only check; the net10.0 run checks this.");
#endif
    }
}
