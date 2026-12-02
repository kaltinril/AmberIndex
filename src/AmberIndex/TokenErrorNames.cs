using System.Globalization;

namespace AmberIndex;

/// <summary>
/// The names of <see cref="TokenErrorKind"/> and <see cref="TokenErrorSeverity"/> values for messages, from a table:
/// never <c>Enum.ToString</c>, which needs reflection metadata that trimming and Native AOT may remove (object model
/// section 5).
/// </summary>
internal static class TokenErrorNames
{
    // Indexed by the kind's value, in declaration order.
    private static readonly string[] Kinds =
    [
        "MalformedJson",
        "MissingRootValue",
        "InvalidUtf8",
        "UnsupportedEncoding",
        "StrictJsonViolation",
        "NestingTooDeep",
        "DuplicateKey",
        "InvalidName",
        "CaseOnlyNameCollision",
        "EmptyName",
        "ValueAndChildren",
        "InvalidRootToken",
        "IncompleteToken",
        "InvalidMember",
        "UnknownProperty",
        "InvalidPropertyValue",
        "MissingType",
        "UnknownType",
        "TypeMismatch",
        "NumberOutOfRange",
        "InvalidAliasSyntax",
        "MissingAliasTarget",
        "AliasToGroup",
        "CircularAlias",
        "InvalidPointer",
        "PointerTargetNotToken",
        "RefAndValue",
        "MissingPointerTarget",
        "ExternalReference",
        "MissingExtendsTarget",
        "ExtendsTargetNotGroup",
        "CircularExtends",
        "ExtendsTooLarge",
        "DependsOnBrokenToken",
        "PathNotFound",
        "UnknownUnit",
        "UnknownColorSpace",
        "InvalidColorHex",
        "ReadFailed",
        "ConversionFailed",
        "FileTooLarge",
        "AliasChainTooLong",
        "LegacyValueForm",
    ];

    // A value this build does not name prints as its number, so TokenError.ToString never throws.
    public static string Of(TokenErrorKind kind) =>
        (uint)kind < (uint)Kinds.Length ? Kinds[(int)kind] : ((int)kind).ToString(CultureInfo.InvariantCulture);

    public static string Of(TokenErrorSeverity severity) => severity == TokenErrorSeverity.Error ? "Error" : "Warning";
}
