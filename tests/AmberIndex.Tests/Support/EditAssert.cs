using System;
using System.Linq;
using Shouldly;

namespace AmberIndex.Tests.Support;

/// <summary>Checks shared by the edit tests: what an applied edit may change, and that a refused one changed nothing.</summary>
internal static class EditAssert
{
    /// <summary>
    /// Asserts that <paramref name="after"/> equals <paramref name="before"/> except for the
    /// <paramref name="oldLength"/> bytes at <paramref name="start"/>, which became <paramref name="replacement"/>: every
    /// byte before and after the edited region is identical.
    /// </summary>
    public static void ConfinedTo(byte[] before, byte[] after, int start, int oldLength, byte[] replacement)
    {
        after.Length.ShouldBe(before.Length - oldLength + replacement.Length, "the length changes only by the replaced text");
        after.Take(start).ToArray().ShouldBe(before.Take(start).ToArray(), "the bytes before the edited region");
        after.Skip(start).Take(replacement.Length).ToArray().ShouldBe(replacement, "the edited region");
        after.Skip(start + replacement.Length).ToArray().ShouldBe(before.Skip(start + oldLength).ToArray(), "the bytes after the edited region");
    }

    /// <summary>
    /// Runs <paramref name="edit"/> and asserts it was refused with <paramref name="kind"/>, as an error, and that the
    /// document's bytes, tree, error list and version are exactly as before (T03.3.1).
    /// </summary>
    public static TokenError Refused(TokenDocument document, Func<TokenDocument, TokenEditResult> edit, TokenErrorKind kind)
    {
        var bytes = document.ToUtf8Bytes();
        var root = document.Root;
        var errors = document.Errors;
        var version = document.Version;

        var result = edit(document);

        result.Applied.ShouldBeFalse();
        var error = result.Error.ShouldNotBeNull();
        error.Kind.ShouldBe(kind);
        error.Severity.ShouldBe(TokenErrorSeverity.Error);
        document.ToUtf8Bytes().ShouldBe(bytes, "a refused edit leaves the bytes unchanged");
        document.Root.ShouldBeSameAs(root, "a refused edit leaves the tree unchanged");
        document.Errors.ShouldBeSameAs(errors, "a refused edit leaves the error list unchanged");
        document.Version.ShouldBe(version, "a refused edit leaves the version unchanged");
        return error;
    }
}
