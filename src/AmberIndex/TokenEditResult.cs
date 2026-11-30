using System.Diagnostics.CodeAnalysis;

namespace AmberIndex;

/// <summary>
/// The outcome of an edit to a <see cref="TokenDocument"/>: either applied, or refused with the reason and the document
/// left exactly as it was (its bytes, tokens, <see cref="TokenDocument.Errors"/> and <see cref="TokenDocument.Version"/>).
/// </summary>
/// <remarks>
/// A refusal is a problem with the edit against this document's content, such as an unknown path or a value of the wrong
/// type, so it is reported here and never thrown. Exceptions are kept for programmer errors, such as a
/// <see langword="null"/> argument.
/// </remarks>
public sealed class TokenEditResult
{
    private static readonly TokenEditResult AppliedResult = new(error: null);

    private TokenEditResult(TokenError? error)
    {
        Error = error;
    }

    /// <summary>
    /// Gets whether the edit was applied. An edit that sets a value the token already has is applied without changing
    /// any text, so <see cref="TokenDocument.Version"/> does not change either.
    /// </summary>
    [MemberNotNullWhen(false, nameof(Error))]
    public bool Applied => Error is null;

    /// <summary>Gets why the edit was refused, or <see langword="null"/> when it was applied.</summary>
    public TokenError? Error { get; }

    internal static TokenEditResult Success => AppliedResult;

    internal static TokenEditResult Refused(TokenError error) => new(error);
}
