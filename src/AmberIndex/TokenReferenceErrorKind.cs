namespace AmberIndex;

/// <summary>Why a <see cref="TokenReference"/> did not resolve in a <see cref="TokenReferenceContext"/>.</summary>
public enum TokenReferenceErrorKind
{
    /// <summary>No token file has the reference's alias.</summary>
    UnknownAlias,

    /// <summary>The aliased token file does not exist.</summary>
    MissingFile,

    /// <summary>The aliased token file could not be opened or read, or its content is not a token file at all (for example malformed JSON).</summary>
    UnreadableFile,

    /// <summary>No token has the path in the file; a group's path included.</summary>
    MissingToken,

    /// <summary>The token is in error (for example its alias leads nowhere) and never had a good value; <see cref="TokenReferenceError.TokenError"/> says why.</summary>
    TokenInError,

    /// <summary>The token resolves, but not to the type asked for; <see cref="TokenReferenceError.ActualType"/> is its type.</summary>
    WrongType,
}
