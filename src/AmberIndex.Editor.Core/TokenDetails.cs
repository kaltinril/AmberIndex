using System;
using System.Collections.Generic;
using System.Globalization;
using System.Text.Json;

namespace AmberIndex.Editor.Core;

/// <summary>What the details pane shows for the selected token or group, taken from one state of the open file.</summary>
public sealed class TokenDetails
{
    private readonly Lazy<ReferenceIndex> references;
    private IReadOnlyList<string>? usedBy;
    private Lazy<string?>? ownType;

    private TokenDetails(TokenInfo info, string? value, double? number, TokenColor? color, IReadOnlyList<TokenError> errors, Lazy<ReferenceIndex> references)
    {
        this.references = references;
        Color = color;
        Number = number;
        Path = info.Path;
        IsGroup = info.IsGroup;
        Type = info.Type;
        Kind = info.Kind;
        Value = value;
        Description = info.Description;
        IsDeprecated = info.IsDeprecated;
        DeprecationReason = info.DeprecationReason;
        Extensions = info.Extensions?.GetRawText();
        IsInherited = info.IsInherited;
        IsInError = info.IsInError;
        Errors = errors;
        Alias = AliasOf(info);
        ValueJson = info.WrittenValue?.GetRawText();
        Uses = [];
    }

    /// <summary>
    /// Returns <paramref name="text"/> trimmed when it is an alias, <c>{group.token}</c>: braces around a path with no
    /// braces or quotes, and not JSON. Null otherwise.
    /// </summary>
    internal static string? AliasText(string text)
    {
        var trimmed = text.Trim();
        if (trimmed.Length < 3 || trimmed[0] != '{' || trimmed[^1] != '}' || trimmed.AsSpan(1, trimmed.Length - 2).IndexOfAny('{', '}', '"') >= 0)
        {
            return null;
        }

        // A one-line JSON object such as { "a": 1 } has the same outer braces; it is a value, not an alias.
        try
        {
            using var json = JsonDocument.Parse(trimmed);
            return null;
        }
        catch (JsonException)
        {
            return trimmed;
        }
    }

    private static string? AliasOf(TokenInfo info) => info.WrittenValue is { Kind: RawValueKind.String } written ? AliasOf(written) : null;

    // The shape is checked on the raw text before decoding (an escaped string is decoded to check it), and a string with an
    // unpaired surrogate escape, which has no text, is no alias: a decode never throws out of the editor.
    private static string? AliasOf(RawTokenValue written)
    {
        var utf8 = written.Utf8.Span;
        var escaped = utf8.IndexOf((byte)'\\') >= 0;
        if (utf8.Length < 5 || (!escaped && (utf8[1] != (byte)'{' || utf8[^2] != (byte)'}')))
        {
            return null;
        }

        try
        {
            using var json = JsonDocument.Parse(written.Utf8);
            return json.RootElement.GetString() is { } text && AliasText(text) == text ? text : null;
        }
        catch (InvalidOperationException)
        {
            return null;
        }
    }

    /// <summary>Gets the dot path, such as <c>Enemy.Speed</c>.</summary>
    public string Path { get; }

    /// <summary>Gets whether this is a group rather than a token.</summary>
    public bool IsGroup { get; }

    /// <summary>Gets the token's determined type or the group's own, or null when there is none.</summary>
    public string? Type { get; }

    /// <summary>
    /// Gets the <c>$type</c> the token or group writes itself, apart from one it takes from a group or an alias, for a type
    /// picker's "inherit" choice; null when it writes none, or exists only through <c>$extends</c>. Read when first asked
    /// for, from the editor's parse of the document's text, made once per version of the document.
    /// </summary>
    public string? OwnType => ownType?.Value;

    /// <summary>Gets what the token's value resolves to; <see cref="TokenValueKind.Raw"/> for a group.</summary>
    public TokenValueKind Kind { get; }

    /// <summary>
    /// Gets the value to show: a <c>number</c> token's resolved value, as the shortest text that reads back as the same
    /// <see cref="double"/>; any other token's resolved value as raw JSON, as written; null for a group, or a token in
    /// error with no value.
    /// </summary>
    public string? Value { get; }

    /// <summary>Gets the alias the token's <c>$value</c> is written as, such as <c>{Enemy.Speed}</c>, or null when it is not one.</summary>
    public string? Alias { get; }

    /// <summary>Gets a <c>color</c> token's resolved color, for a swatch; null for any other token, a group, or a color in error.</summary>
    public TokenColor? Color { get; }

    /// <summary>Gets the <c>$description</c>, or null when there is none.</summary>
    public string? Description { get; }

    /// <summary>Gets whether the token or group is deprecated, by its own <c>$deprecated</c> or a group's above it.</summary>
    public bool IsDeprecated { get; }

    /// <summary>Gets the reason the deprecating <c>$deprecated</c> gives, or null for the boolean form or when not deprecated.</summary>
    public string? DeprecationReason { get; }

    /// <summary>Gets <c>$extensions</c> as written, as JSON text, or null when there is none.</summary>
    public string? Extensions { get; }

    /// <summary>Gets whether it exists only by inheritance through <c>$extends</c>.</summary>
    public bool IsInherited { get; }

    /// <summary>
    /// Gets, for a token or group that exists only through <c>$extends</c>, where to edit it instead; null otherwise. The
    /// listing does not name the extended group, so the note says how to find it.
    /// </summary>
    public string? InheritedNote => IsInherited
        ? "Inherited through $extends: edit the token it comes from, in the group named by the $extends above it."
        : null;

    /// <summary>Gets whether an error (not a warning) of the open file names this token or group.</summary>
    public bool IsInError { get; }

    /// <summary>Gets the problems of the open file that belong to this token or group, warnings included.</summary>
    public IReadOnlyList<TokenError> Errors { get; }

    /// <summary>Gets whether the token's <c>$value</c> is written as an alias (<see cref="Alias"/>), so an editor shows the alias, not its target.</summary>
    public bool IsAlias => Alias is not null;

    /// <summary>
    /// Gets the token's resolved value as the library's typed value for its type: a <see cref="double"/> for a
    /// <c>number</c> token, else a <see cref="TokenColor"/>, <see cref="TokenDimension"/>, <see cref="TokenDuration"/>,
    /// <see cref="TokenFontFamily"/>, <see cref="TokenFontWeight"/>, <see cref="TokenCubicBezier"/>,
    /// <see cref="TokenStrokeStyle"/>, <see cref="TokenBorder"/>, <see cref="TokenShadow"/>, <see cref="TokenGradient"/>,
    /// <see cref="TokenTransition"/> or <see cref="TokenTypography"/>, the kinds
    /// <see cref="EditorViewModel.EditTypedValue(object)"/> takes. Null for a group, a token in error, and a token of a type kept
    /// as raw JSON.
    /// </summary>
    public object? TypedValue { get; private init; }

    /// <summary>Gets how to name the token in an alias, such as <c>{Enemy.Speed}</c>, for copying; null for a group.</summary>
    public string? AliasReference => IsGroup ? null : "{" + Path + "}";

    /// <summary>
    /// Gets the token's <c>$value</c> exactly as the file writes it (an alias stays an alias), for copying; null for a group
    /// and for a token whose value is a <c>$ref</c> pointer.
    /// </summary>
    public string? ValueJson { get; }

    /// <summary>
    /// Gets the alias chain from the token to its final value, one step per token the chain names, with its resolved value;
    /// empty when the value is not an alias. The chain ends at a step that names no token, or before one it already named.
    /// </summary>
    /// <remarks>Curly-brace aliases and <c>$ref</c> pointers are followed alike (<see cref="TokenInfo.ReferencedPath"/>).</remarks>
    public IReadOnlyList<TokenReferenceStep> Uses { get; private init; }

    /// <summary>
    /// Gets the dot paths of every token whose written value names this token, as a whole-value alias or <c>$ref</c>, or
    /// inside a composite value (a shadow's <c>"color": "{Brand.Red}"</c> or <c>{"$ref": "#/Brand/Red"}</c>), in document order; for a group, the tokens outside it that name
    /// anything in it. Worked out when first read.
    /// </summary>
    public IReadOnlyList<string> UsedBy => usedBy ??= references.Value.UsedBy(Path, IsGroup);

    /// <summary>
    /// Gets the layer that defines the token, whose value is the one shown and whose file an edit changes; null for a group,
    /// and when only one file is open.
    /// </summary>
    public EditorLayer? Layer { get; private init; }

    /// <summary>
    /// Gets what the layers below <see cref="Layer"/> write at the same path, hidden by it, the nearest layer first; empty
    /// when none does, for a group, and when only one file is open.
    /// </summary>
    public IReadOnlyList<OverriddenValue> Overridden { get; private init; } = [];

    // A number token's resolved value, which Value shows as text; null otherwise.
    internal double? Number { get; }

    internal static TokenDetails Describe(TokenSet set, TokenInfo info, IReadOnlyList<TokenError> errors, Lazy<ReferenceIndex> references, Func<string, string?>? ownTypeOf, EditorLayer? layer, IReadOnlyList<OverriddenValue> overridden)
    {
        double? resolved = info.Kind == TokenValueKind.Number && set.TryGetDouble(info.Path, out var number) ? number : null;
        var path = info.Path;
        return new TokenDetails(info, ShownValue(set, info), resolved, ColorOf(set, info), errors, references)
        {
            TypedValue = info.IsGroup || info.IsInError ? null : TypedValueOf(set, info),
            Uses = Chain(set, info),
            Layer = layer,
            Overridden = overridden,
            ownType = ownTypeOf is null || info.IsInherited ? null : new Lazy<string?>(() => ownTypeOf(path)),
        };
    }

    // The reads return false for a group's path and for a token in error with no value.
    internal static string? ShownValue(TokenSet set, TokenInfo info)
    {
        if (info.Kind == TokenValueKind.Number)
        {
            return set.TryGetDouble(info.Path, out var number) ? number.ToString("R", CultureInfo.InvariantCulture) : null;
        }

        return set.TryGetRaw(info.Path, out var raw) ? raw.GetRawText() : null;
    }

    private static object? TypedValueOf(TokenSet set, TokenInfo info)
    {
        var path = info.Path;
        return info.Kind switch
        {
            TokenValueKind.Number when set.TryGetDouble(path, out var value) => value,
            TokenValueKind.Dimension when set.TryGetDimension(path, out var value) => value,
            TokenValueKind.Duration when set.TryGetDuration(path, out var value) => value,
            TokenValueKind.FontWeight when set.TryGetFontWeight(path, out var value) => value,
            TokenValueKind.FontFamily when set.TryGetFontFamily(path, out var value) => value,
            TokenValueKind.Color when set.TryGetColor(path, out var value) => value,
            TokenValueKind.CubicBezier when set.TryGetCubicBezier(path, out var value) => value,
            TokenValueKind.StrokeStyle when set.TryGetStrokeStyle(path, out var value) => value,
            TokenValueKind.Border when set.TryGetBorder(path, out var value) => value,
            TokenValueKind.Transition when set.TryGetTransition(path, out var value) => value,
            TokenValueKind.Shadow when set.TryGetShadow(path, out var value) => value,
            TokenValueKind.Gradient when set.TryGetGradient(path, out var value) => value,
            TokenValueKind.Typography when set.TryGetTypography(path, out var value) => value,
            _ => null,
        };
    }

    private static List<TokenReferenceStep> Chain(TokenSet set, TokenInfo info)
    {
        var steps = new List<TokenReferenceStep>();
        var named = new HashSet<string>(StringComparer.Ordinal) { info.Path };
        for (var target = info.ReferencedPath; target is not null;)
        {
            if (!named.Add(target))
            {
                break;
            }

            if (!set.TryGetInfo(target, out var next) || next is null || next.IsGroup)
            {
                steps.Add(new TokenReferenceStep(target, null, null, exists: false));
                break;
            }

            steps.Add(new TokenReferenceStep(target, ShownValue(set, next), AliasOf(next), exists: true));
            target = next.ReferencedPath;
        }

        return steps;
    }

    /// <summary>Returns a <c>color</c> token's resolved color, or null for anything else or a color in error.</summary>
    internal static TokenColor? ColorOf(TokenSet set, TokenInfo info) =>
        info.Kind == TokenValueKind.Color && set.TryGetColor(info.Path, out var color) ? color : null;
}
