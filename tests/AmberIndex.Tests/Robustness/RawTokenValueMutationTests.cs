using System;
using System.Collections.Generic;
using System.Linq;
using System.Text;
using System.Text.Json;
using AmberIndex.Tests.Support;
using Shouldly;
using Xunit;

namespace AmberIndex.Tests.Robustness;

/// <summary>
/// Mutation tests of <see cref="RawTokenValue"/>'s internal constructors (T13.3.1), over slices of mutated whole fixture
/// files, the buffers the document loader will hand them. The checking constructor throws only its documented exceptions,
/// exactly when its arguments call for them; a value it builds reports its bytes, kind, text, equality and hash
/// consistently, equals the same bytes held anywhere else, and equals what the trusting constructor builds from the same
/// slice and kind.
/// </summary>
public sealed class RawTokenValueMutationTests
{
    private const int CasesPerSeed = 1000;

    private static readonly byte[] ValueStarts = Encoding.ASCII.GetBytes("{[\"-0123456789tfn \t\r\n");

    public static TheoryData<ulong> Seeds => MutationHarness.SeedData;

    [Theory]
    [MemberData(nameof(Seeds))]
    public void Slices_of_mutated_files_build_values_or_throw_only_the_documented_exceptions(ulong seed)
    {
        var result = MutationHarness.Run(seed, MutationHarness.CasesPerSeed(CasesPerSeed), Draw, slice =>
        {
            var expected = Expect(slice);
            RawTokenValue raw;
            try
            {
                raw = new RawTokenValue(slice.Buffer, slice.Start, slice.Length, slice.Type);
            }
            catch (ArgumentOutOfRangeException exception)
            {
                exception.ParamName.ShouldBe(expected.OutOfRangeParameter, "ArgumentOutOfRangeException.ParamName");
                return false;
            }
            catch (ArgumentException exception) when (exception.GetType() == typeof(ArgumentException))
            {
                expected.OutOfRangeParameter.ShouldBeNull("the slice is outside the buffer");
                expected.Kind.ShouldBeNull("the slice starts with a JSON value");
                exception.ParamName.ShouldBe("start");
                return false;
            }

            expected.OutOfRangeParameter.ShouldBeNull("the constructor accepted a slice outside the buffer");
            expected.Kind.ShouldNotBeNull("the constructor accepted a slice that does not start with a JSON value");
            CheckValue(raw, slice, expected.Kind!.Value);
            return true;
        });

        result.ShouldSatisfyAllConditions(
            () => result.Accepted.ShouldBeGreaterThan(result.Cases / 5),
            () => result.Rejected.ShouldBeGreaterThan(result.Cases / 20));
    }

    // Exhaustive where the random draw is thin: every byte value as the first significant byte, bare and after each
    // whitespace byte, between other bytes of a buffer.
    [Fact]
    public void Every_first_byte_builds_a_value_or_is_refused_as_documented()
    {
        var failures = new List<string>();
        foreach (var lead in new[] { string.Empty, " ", "\t", "\r\n", " \n\t" })
        {
            for (var b = 0; b < 256; b++)
            {
                var value = new List<byte>(Encoding.ASCII.GetBytes(lead)) { (byte)b, (byte)'1' }.ToArray();
                var buffer = Encoding.ASCII.GetBytes("{\"a\": ").Concat(value).Concat(Encoding.ASCII.GetBytes("}")).ToArray();
                var slice = new Slice(buffer, 6, value.Length, null);
                var expected = Expect(slice).Kind;
                string actual;
                try
                {
                    actual = new RawTokenValue(buffer, 6, value.Length, null).Kind.ToString();
                }
                catch (ArgumentException exception) when (exception.GetType() == typeof(ArgumentException))
                {
                    actual = "refused";
                }

                if (actual != (expected?.ToString() ?? "refused"))
                {
                    failures.Add($"{slice}: expected {expected?.ToString() ?? "refused"}, got {actual}");
                }
            }
        }

        failures.ShouldBeEmpty();
    }

    private static void CheckValue(RawTokenValue raw, Slice slice, RawValueKind kind)
    {
        var bytes = slice.Buffer.AsSpan(slice.Start, slice.Length).ToArray();
        raw.Kind.ShouldBe(kind);
        raw.Type.ShouldBe(slice.Type);
        raw.Utf8.ToArray().ShouldBe(bytes);
        raw.GetRawText().ShouldBe(Encoding.UTF8.GetString(bytes), "GetRawText");
        raw.ToString().ShouldBe(raw.GetRawText());

        // The independent route for the kind: when the slice is exactly one strict JSON value, the reader's first token.
        if (ReaderKind(bytes) is { } readerKind)
        {
            kind.ShouldBe(readerKind, "the reader's first token");
        }

        // The same bytes in a buffer of their own, at offset 0.
        var copy = new RawTokenValue(bytes, 0, bytes.Length, slice.Type);
        copy.Equals(raw).ShouldBeTrue("the same bytes elsewhere");
        (copy == raw).ShouldBeTrue();
        copy.GetHashCode().ShouldBe(raw.GetHashCode());
        copy.Kind.ShouldBe(kind);

        // The trusting constructor the tree builder calls, given the kind the checking one found.
        var trusted = new RawTokenValue(slice.Buffer, slice.Start, slice.Length, kind, slice.Type);
        trusted.Equals(raw).ShouldBeTrue("the trusting constructor");
        trusted.Kind.ShouldBe(kind);
        trusted.GetHashCode().ShouldBe(raw.GetHashCode());

        // A different type is a different value.
        var retyped = new RawTokenValue(bytes, 0, bytes.Length, slice.Type is null ? "number" : null);
        (retyped != raw).ShouldBeTrue("a different type");
    }

    private static Expected Expect(Slice slice)
    {
        if (slice.Start < 0 || slice.Start > slice.Buffer.Length)
        {
            return new Expected("start", null);
        }

        if (slice.Length < 0 || slice.Length > slice.Buffer.Length - slice.Start)
        {
            return new Expected("length", null);
        }

        for (var i = slice.Start; i < slice.Start + slice.Length; i++)
        {
            var b = slice.Buffer[i];
            if (b is (byte)' ' or (byte)'\t' or (byte)'\n' or (byte)'\r')
            {
                continue;
            }

            RawValueKind? kind = b switch
            {
                (byte)'{' => RawValueKind.Object,
                (byte)'[' => RawValueKind.Array,
                (byte)'"' => RawValueKind.String,
                (byte)'t' => RawValueKind.True,
                (byte)'f' => RawValueKind.False,
                (byte)'n' => RawValueKind.Null,
                (byte)'-' => RawValueKind.Number,
                >= (byte)'0' and <= (byte)'9' => RawValueKind.Number,
                _ => null,
            };
            return new Expected(null, kind);
        }

        return new Expected(null, null);
    }

    private static RawValueKind? ReaderKind(byte[] bytes)
    {
        try
        {
            var reader = new Utf8JsonReader(bytes);
            if (!reader.Read())
            {
                return null;
            }

            var kind = reader.TokenType switch
            {
                JsonTokenType.StartObject => RawValueKind.Object,
                JsonTokenType.StartArray => RawValueKind.Array,
                JsonTokenType.String => RawValueKind.String,
                JsonTokenType.Number => RawValueKind.Number,
                JsonTokenType.True => RawValueKind.True,
                JsonTokenType.False => RawValueKind.False,
                JsonTokenType.Null => RawValueKind.Null,
                _ => (RawValueKind?)null,
            };
            reader.Skip();
            return reader.Read() ? null : kind;
        }
        catch (JsonException)
        {
            return null;
        }
    }

    // A mutated whole file, then a slice of it: usually a token's own span shifted a little, sometimes anything, and now
    // and then outside the buffer.
    private static MutationCase<Slice> Draw(Mutator mutator)
    {
        var file = mutator.Pick(MutationCorpus.Files);
        var applied = new List<MutationKind>();
        var buffer = mutator.OneIn(8) ? (byte[])file.Bytes.Clone() : mutator.Mutate(file.Bytes, applied);
        int start, length;
        switch (mutator.Next(10))
        {
            case 0:
                start = mutator.Pick(new[] { -1, int.MinValue, buffer.Length, buffer.Length + 1, int.MaxValue });
                length = mutator.Next(4);
                break;
            case 1:
                start = mutator.Next(buffer.Length + 1);
                length = mutator.Pick(new[] { -1, int.MinValue, buffer.Length - start + 1, int.MaxValue });
                break;
            case 2:
            case 3:
            case 4:
                start = mutator.Next(buffer.Length + 1);
                length = mutator.Next(Math.Min(buffer.Length - start, 512) + 1);
                break;
            default:
                // Start at a value-like byte so most cases build a value.
                start = mutator.Next(buffer.Length + 1);
                while (start < buffer.Length && Array.IndexOf(ValueStarts, buffer[start]) < 0)
                {
                    start++;
                }

                length = mutator.Next(Math.Min(buffer.Length - start, 512) + 1);
                break;
        }

        var type = mutator.Pick(new[] { null, "color", "dimension", "number", "unknown-type" });
        var slice = new Slice(buffer, start, length, type);
        return new MutationCase<Slice>(slice, buffer.Length, file.Name, applied, s => s.ToString());
    }

    private sealed class Expected
    {
        public Expected(string? outOfRangeParameter, RawValueKind? kind)
        {
            OutOfRangeParameter = outOfRangeParameter;
            Kind = kind;
        }

        public string? OutOfRangeParameter { get; }

        public RawValueKind? Kind { get; }
    }

    private sealed class Slice
    {
        public Slice(byte[] buffer, int start, int length, string? type)
        {
            Buffer = buffer;
            Start = start;
            Length = length;
            Type = type;
        }

        public byte[] Buffer { get; }

        public int Start { get; }

        public int Length { get; }

        public string? Type { get; }

        public override string ToString()
        {
            var inRange = Start >= 0 && Start <= Buffer.Length && Length >= 0 && Length <= Buffer.Length - Start;
            var shown = inRange ? MutationHarness.ShowBytes(Buffer.AsSpan(Start, Length).ToArray()) : "(outside the buffer)";
            return $"start {Start}, length {Length} of {Buffer.Length} bytes, type {Type ?? "null"}: {shown}";
        }
    }
}
