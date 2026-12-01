using System;
using System.Collections.Generic;
using System.Globalization;
using System.Text.Json;

namespace AmberIndex.Editor.Core;

/// <summary>What the details pane shows for the selected token or group, taken from one state of the open file.</summary>
public sealed class TokenDetails
{
    private TokenDetails(TokenInfo info, string? value, double? number, TokenColor? color, IReadOnlyList<TokenError> errors)
    {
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
        Alias = info.WrittenValue is { Kind: RawValueKind.String } written ? AliasOf(written) : null;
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

    // A number token's resolved value, which Value shows as text; null otherwise.
    internal double? Number { get; }

    internal static TokenDetails Describe(TokenSet set, TokenInfo info, IReadOnlyList<TokenError> errors)
    {
        // The reads return false for a group's path and for a token in error with no value.
        string? value = null;
        double? resolved = null;
        if (info.Kind == TokenValueKind.Number)
        {
            if (set.TryGetDouble(info.Path, out var number))
            {
                value = number.ToString("R", CultureInfo.InvariantCulture);
                resolved = number;
            }
        }
        else if (set.TryGetRaw(info.Path, out var raw))
        {
            value = raw.GetRawText();
        }

        return new TokenDetails(info, value, resolved, ColorOf(set, info), errors);
    }

    /// <summary>Returns a <c>color</c> token's resolved color, or null for anything else or a color in error.</summary>
    internal static TokenColor? ColorOf(TokenSet set, TokenInfo info) =>
        info.Kind == TokenValueKind.Color && set.TryGetColor(info.Path, out var color) ? color : null;
}
