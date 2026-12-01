using System.Globalization;

namespace AmberIndex;

/// <summary>
/// The names of <see cref="TokenErrorKind"/> and <see cref="TokenErrorSeverity"/> values for messages, from a switch:
/// never <c>Enum.ToString</c>, which needs reflection metadata that trimming and Native AOT may remove (object model
/// section 5).
/// </summary>
internal static class TokenErrorNames
{
    public static string Of(TokenErrorKind kind) => kind switch
    {
        TokenErrorKind.MalformedJson => "MalformedJson",
        TokenErrorKind.MissingRootValue => "MissingRootValue",
        TokenErrorKind.InvalidUtf8 => "InvalidUtf8",
        TokenErrorKind.UnsupportedEncoding => "UnsupportedEncoding",
        TokenErrorKind.StrictJsonViolation => "StrictJsonViolation",
        TokenErrorKind.NestingTooDeep => "NestingTooDeep",
        TokenErrorKind.DuplicateKey => "DuplicateKey",
        TokenErrorKind.InvalidName => "InvalidName",
        TokenErrorKind.CaseOnlyNameCollision => "CaseOnlyNameCollision",
        TokenErrorKind.EmptyName => "EmptyName",
        TokenErrorKind.ValueAndChildren => "ValueAndChildren",
        TokenErrorKind.InvalidRootToken => "InvalidRootToken",
        TokenErrorKind.IncompleteToken => "IncompleteToken",
        TokenErrorKind.InvalidMember => "InvalidMember",
        TokenErrorKind.UnknownProperty => "UnknownProperty",
        TokenErrorKind.InvalidPropertyValue => "InvalidPropertyValue",
        TokenErrorKind.MissingType => "MissingType",
        TokenErrorKind.UnknownType => "UnknownType",
        TokenErrorKind.TypeMismatch => "TypeMismatch",
        TokenErrorKind.NumberOutOfRange => "NumberOutOfRange",
        TokenErrorKind.InvalidAliasSyntax => "InvalidAliasSyntax",
        TokenErrorKind.MissingAliasTarget => "MissingAliasTarget",
        TokenErrorKind.AliasToGroup => "AliasToGroup",
        TokenErrorKind.CircularAlias => "CircularAlias",
        TokenErrorKind.InvalidPointer => "InvalidPointer",
        TokenErrorKind.PointerTargetNotToken => "PointerTargetNotToken",
        TokenErrorKind.RefAndValue => "RefAndValue",
        TokenErrorKind.MissingPointerTarget => "MissingPointerTarget",
        TokenErrorKind.ExternalReference => "ExternalReference",
        TokenErrorKind.MissingExtendsTarget => "MissingExtendsTarget",
        TokenErrorKind.ExtendsTargetNotGroup => "ExtendsTargetNotGroup",
        TokenErrorKind.CircularExtends => "CircularExtends",
        TokenErrorKind.ExtendsTooLarge => "ExtendsTooLarge",
        TokenErrorKind.DependsOnBrokenToken => "DependsOnBrokenToken",
        TokenErrorKind.PathNotFound => "PathNotFound",
        TokenErrorKind.UnknownUnit => "UnknownUnit",
        TokenErrorKind.UnknownColorSpace => "UnknownColorSpace",
        TokenErrorKind.InvalidColorHex => "InvalidColorHex",
        TokenErrorKind.ReadFailed => "ReadFailed",
        TokenErrorKind.ConversionFailed => "ConversionFailed",
        TokenErrorKind.FileTooLarge => "FileTooLarge",
        TokenErrorKind.AliasChainTooLong => "AliasChainTooLong",
        TokenErrorKind.LegacyValueForm => "LegacyValueForm",
        // A value this build does not name prints as its number, so TokenError.ToString never throws.
        _ => ((int)kind).ToString(CultureInfo.InvariantCulture),
    };

    public static string Of(TokenErrorSeverity severity) => severity == TokenErrorSeverity.Error ? "Error" : "Warning";
}
