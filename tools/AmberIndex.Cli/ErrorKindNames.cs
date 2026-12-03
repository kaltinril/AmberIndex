using System.Globalization;

namespace AmberIndex.Cli;

/// <summary>
/// The names of <see cref="TokenErrorKind"/> values as the tool prints them, from a table: never <c>Enum.ToString</c>,
/// which needs reflection metadata Native AOT may remove. A test holds each name to the enum's.
/// </summary>
internal static class ErrorKindNames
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

    // A kind added to the library after this build prints as its number rather than failing the run.
    public static string Of(TokenErrorKind kind) =>
        (uint)kind < (uint)Kinds.Length ? Kinds[(int)kind] : ((int)kind).ToString(CultureInfo.InvariantCulture);
}
