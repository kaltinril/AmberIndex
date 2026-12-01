using System;
using System.Collections.Generic;
using System.Collections.ObjectModel;

namespace AmberIndex.Mapping;

/// <summary>
/// Asks the AmberIndex source generator to read objects of <see cref="Type"/> from a token set: put it on a
/// <c>partial</c> class (the context), which gets <c>Populate</c>, <c>Create</c> and <c>Bind</c> methods for each such
/// type. No reflection runs; the attribute has no behavior of its own.
/// </summary>
[AttributeUsage(AttributeTargets.Class, AllowMultiple = true, Inherited = false)]
public sealed class TokenMappableAttribute : Attribute
{
    /// <summary>Creates the attribute.</summary>
    /// <param name="type">The type whose objects the context reads.</param>
    public TokenMappableAttribute(Type type)
    {
        Type = type;
    }

    /// <summary>Gets the type whose objects the context reads.</summary>
    public Type Type { get; }
}

/// <summary>Reads a member from an absolute token path instead of the one below the base path, such as <c>Shared.Gravity</c>.</summary>
[AttributeUsage(AttributeTargets.Property | AttributeTargets.Field, Inherited = false)]
public sealed class TokenPathAttribute : Attribute
{
    /// <summary>Creates the attribute.</summary>
    /// <param name="path">The token's dot path.</param>
    public TokenPathAttribute(string path)
    {
        Path = path;
    }

    /// <summary>Gets the token's dot path.</summary>
    public string Path { get; }
}

/// <summary>Makes a missing token for the member an error in the mapping result, instead of leaving the member as it is.</summary>
[AttributeUsage(AttributeTargets.Property | AttributeTargets.Field, Inherited = false)]
public sealed class TokenRequiredAttribute : Attribute
{
}

/// <summary>
/// Lets a context match token names to members ignoring case (ordinal) when no name matches exactly; two names that match
/// one member that way are an ambiguity error. Names are case-sensitive in DTCG (spec 5.1.1), so this is opt-in.
/// </summary>
[AttributeUsage(AttributeTargets.Class, Inherited = false)]
public sealed class TokenCaseInsensitiveAttribute : Attribute
{
}

/// <summary>Why a member was not read from its token.</summary>
public enum TokenMappingErrorKind
{
    /// <summary>A <see cref="TokenRequiredAttribute"/> member has no token.</summary>
    MissingRequired,

    /// <summary>The token's value does not convert to the member's type: another type, a fraction into an integer, a number out of range, an undefined enum value.</summary>
    ConversionFailed,

    /// <summary>The token is in error; the member keeps its value.</summary>
    TokenInError,

    /// <summary>More than one token matches the member ignoring case.</summary>
    Ambiguous,
}

/// <summary>One problem a mapping found: the token path, the member and why.</summary>
public sealed class TokenMappingError
{
    /// <summary>Creates an error; generated mappers create them.</summary>
    /// <param name="kind">Why the member was not read.</param>
    /// <param name="path">The token's dot path.</param>
    /// <param name="member">The member, as <c>Type.Member</c>.</param>
    /// <param name="message">What happened, for a person.</param>
    public TokenMappingError(TokenMappingErrorKind kind, string path, string member, string message)
    {
        Kind = kind;
        Path = path;
        Member = member;
        Message = message;
    }

    /// <summary>Gets why the member was not read.</summary>
    public TokenMappingErrorKind Kind { get; }

    /// <summary>Gets the token's dot path.</summary>
    public string Path { get; }

    /// <summary>Gets the member, as <c>Type.Member</c>.</summary>
    public string Member { get; }

    /// <summary>Gets what happened, for a person.</summary>
    public string Message { get; }

    /// <inheritdoc/>
    public override string ToString() => Kind switch
    {
        TokenMappingErrorKind.MissingRequired => "MissingRequired",
        TokenMappingErrorKind.ConversionFailed => "ConversionFailed",
        TokenMappingErrorKind.TokenInError => "TokenInError",
        _ => "Ambiguous",
    } + " at '" + Path + "' (" + Member + "): " + Message;
}

