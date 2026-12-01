using System;
using System.Linq;
using System.Text;
using AmberIndex.Tests.Support;
using Shouldly;
using Xunit;

namespace AmberIndex.Tests.Robustness;

/// <summary>
/// Substituting the <c>{"$ref"}</c> objects inside typed values (F10.1) stays bounded on hostile input: many small tokens
/// that each point into one large value would otherwise copy it once per token, so the bytes substituted in one resolve are
/// limited like the path text findings build (the long-name rule, T13.2.4): a fixed allowance plus a multiple of the
/// file's size. A token past the limit is a <see cref="TokenErrorKind.TypeMismatch"/> error and has no value.
/// </summary>
public sealed class ValueSubstitutionWorkTests
{
    private const int GuardSeconds = Guard.HangSeconds;

    [Fact]
    public void Many_tokens_pointing_into_one_large_value_are_limited()
    {
        const int Tokens = 2000;
        var json = new StringBuilder("{\"big\": {\"$type\": \"fontFamily\", \"$value\": \"").Append('x', 100_000).Append("\"}");
        for (var i = 0; i < Tokens; i++)
        {
            json.Append(", \"f").Append(i).Append("\": {\"$type\": \"fontFamily\", \"$value\": [{\"$ref\": \"#/big/$value\"}]}");
        }

        var text = json.Append('}').ToString();
        var document = TokenDocument.Load(text);
        var set = new TokenSet();

        var allocated = Guard.Within(GuardSeconds, () =>
        {
#if NET
            var before = GC.GetAllocatedBytesForCurrentThread();
            set.AddLayer(document);
            return GC.GetAllocatedBytesForCurrentThread() - before;
#else
            set.AddLayer(document);
            return 0L;
#endif
        });

        allocated.ShouldBeLessThan(100L * 1024 * 1024);

        var resolved = Enumerable.Range(0, Tokens).Count(i => set.TryGetFontFamily("f" + i, out _));
        resolved.ShouldBeGreaterThan(0);
        resolved.ShouldBeLessThan(Tokens);
        var limited = set.Errors.Where(e => e.Kind == TokenErrorKind.TypeMismatch).ToList();
        limited.Count.ShouldBe(Tokens - resolved);
        limited[0].Message.ShouldContain("larger than the file allows", Case.Sensitive);
    }
}
