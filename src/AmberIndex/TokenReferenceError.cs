namespace AmberIndex;

/// <summary>Why a <see cref="TokenReference"/> did not resolve: a value, never thrown.</summary>
public sealed class TokenReferenceError
{
    internal TokenReferenceError(TokenReferenceErrorKind kind, TokenReference reference, string? filePath, string message, TokenError? tokenError = null, string? actualType = null)
    {
        Kind = kind;
        Reference = reference;
        FilePath = filePath;
        Message = message;
        TokenError = tokenError;
        ActualType = actualType;
    }

    /// <summary>Gets what went wrong.</summary>
    public TokenReferenceErrorKind Kind { get; }

    /// <summary>Gets the reference that did not resolve.</summary>
    public TokenReference Reference { get; }

    /// <summary>Gets the full path of the aliased token file, or <see langword="null"/> for <see cref="TokenReferenceErrorKind.UnknownAlias"/>.</summary>
    public string? FilePath { get; }

    /// <summary>Gets a message for a person, naming the reference and the problem.</summary>
    public string Message { get; }

    /// <summary>
    /// Gets the token file's own error behind the problem: the token's error for <see cref="TokenReferenceErrorKind.TokenInError"/>,
    /// or the file's load error for <see cref="TokenReferenceErrorKind.UnreadableFile"/> when its content is the cause. Otherwise <see langword="null"/>.
    /// </summary>
    public TokenError? TokenError { get; }

    /// <summary>Gets the token's type for <see cref="TokenReferenceErrorKind.WrongType"/>, or <see langword="null"/>.</summary>
    public string? ActualType { get; }

    /// <inheritdoc/>
    public override string ToString() => Kind + ": " + Message;
}
