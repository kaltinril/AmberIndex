using System;
using System.Collections.Generic;
using System.Text;
using System.Text.Json;
using AmberIndex.Internal;
using AmberIndex.Internal.Numbers;
using AmberIndex.Reading;
using AmberIndex.Resolving;
using AmberIndex.Writing;

namespace AmberIndex;

/// <content>
/// Typed value edits: <c>SetValue</c> with a value of an official type changes only the text of the parts of the
/// <c>$value</c> that differ, keeping the value's member order, formatting and unknown members where its shape is
/// unchanged, and an alias or <c>$ref</c> inside it whose resolved value is unchanged.
/// </content>
public sealed partial class TokenDocument
{
    /// <summary>
    /// Sets a <c>dimension</c> token's value. Only the parts that change are rewritten: a number whose text reads back as
    /// the same <see cref="double"/>, a unit already written, an alias or <c>$ref</c> inside the value that resolves to
    /// the same thing, members the type does not define, member order and formatting are kept. A part whose shape differs
    /// (a string, an alias where an object is needed, an array of another length) is written whole, on one line.
    /// </summary>
    /// <param name="path">The token's dot path, such as <c>spacing.small</c>. Case-sensitive.</param>
    /// <param name="value">The new value.</param>
    /// <returns>
    /// The result: applied, or refused with a <see cref="TokenError"/> and the document unchanged, for the reasons of
    /// <see cref="SetValue(string, double)"/> with the type read as <c>dimension</c>: the token must be a <c>dimension</c>
    /// token now and after the edit, and must resolve after it.
    /// </returns>
    /// <exception cref="ArgumentNullException"><paramref name="path"/> is <see langword="null"/>.</exception>
    /// <remarks>
    /// When the current value already equals <paramref name="value"/> (by the value type's equality), the edit is
    /// applied without changing any text, so <see cref="Version"/> stays the same.
    /// <para>When the document is a layer of a <see cref="TokenSet"/>, an applied edit updates the set at once and raises its events, after the document's lock is released.</para>
    /// </remarks>
    public TokenEditResult SetValue(string path, TokenDimension value) => SetTyped(path, "dimension", value, TypedJson.Of(value));

    /// <summary>Sets a <c>duration</c> token's value, rewriting only the parts that change, as for <see cref="SetValue(string, TokenDimension)"/>.</summary>
    /// <param name="path">The token's dot path, such as <c>motion.fast</c>. Case-sensitive.</param>
    /// <param name="value">The new value.</param>
    /// <returns>The result, as for <see cref="SetValue(string, TokenDimension)"/> with the type read as <c>duration</c>.</returns>
    /// <exception cref="ArgumentNullException"><paramref name="path"/> is <see langword="null"/>.</exception>
    /// <remarks>When the document is a layer of a <see cref="TokenSet"/>, an applied edit updates the set at once and raises its events, after the document's lock is released.</remarks>
    public TokenEditResult SetValue(string path, TokenDuration value) => SetTyped(path, "duration", value, TypedJson.Of(value));

    /// <summary>
    /// Sets a <c>color</c> token's value, rewriting only the parts that change, as for
    /// <see cref="SetValue(string, TokenDimension)"/>. A <c>none</c> component is written <c>"none"</c>; an alpha of 1 and
    /// a null <see cref="TokenColor.Hex"/> are not written, and an alpha of 1 already written is kept. The value keeps the
    /// form the token has: a hex string (<c>"#9c0606"</c>) stays one where <see cref="TokenColorForm.Hex"/> can hold the
    /// new value (a three- or four-digit hex string is rewritten with six or eight digits), and anything else is written as an object.
    /// </summary>
    /// <param name="path">The token's dot path, such as <c>brand.primary</c>. Case-sensitive.</param>
    /// <param name="value">The new value.</param>
    /// <returns>The result, as for <see cref="SetValue(string, TokenDimension)"/> with the type read as <c>color</c>.</returns>
    /// <exception cref="ArgumentNullException"><paramref name="path"/> is <see langword="null"/>.</exception>
    /// <remarks>When the document is a layer of a <see cref="TokenSet"/>, an applied edit updates the set at once and raises its events, after the document's lock is released.</remarks>
    public TokenEditResult SetValue(string path, TokenColor value) => SetTyped(path, "color", value, null);

    /// <summary>
    /// Sets a <c>color</c> token's value in <paramref name="form"/>, whatever form the token has now, as for
    /// <see cref="SetValue(string, TokenColor)"/>. A token already in that form changes only the text that differs.
    /// </summary>
    /// <param name="path">The token's dot path, such as <c>brand.primary</c>. Case-sensitive.</param>
    /// <param name="value">The new value.</param>
    /// <param name="form">The form to write; <see cref="TokenColorForm.Hex"/> falls back to the object for a color no hex string holds exactly.</param>
    /// <returns>
    /// The result, as for <see cref="SetValue(string, TokenDimension)"/> with the type read as <c>color</c>; a document loaded
    /// with <see cref="TokenLoadOptions.Strict"/> refuses to make a token a hex string, with <see cref="TokenErrorKind.LegacyValueForm"/>
    /// (an edit adds no error, so a token already written as one stays one).
    /// </returns>
    /// <exception cref="ArgumentNullException"><paramref name="path"/> is <see langword="null"/>.</exception>
    /// <remarks>When the document is a layer of a <see cref="TokenSet"/>, an applied edit updates the set at once and raises its events, after the document's lock is released.</remarks>
    public TokenEditResult SetValue(string path, TokenColor value, TokenColorForm form) => SetTyped(path, "color", value, TypedJson.Of(value, form == TokenColorForm.Hex));

    /// <summary>Sets a <c>fontWeight</c> token's value: its name when it has one, else its number, rewriting only what changes.</summary>
    /// <param name="path">The token's dot path, such as <c>typography.bold</c>. Case-sensitive.</param>
    /// <param name="value">The new value.</param>
    /// <returns>The result, as for <see cref="SetValue(string, TokenDimension)"/> with the type read as <c>fontWeight</c>.</returns>
    /// <exception cref="ArgumentNullException"><paramref name="path"/> is <see langword="null"/>.</exception>
    /// <exception cref="ArgumentException"><paramref name="value"/> is the default, which no file can hold.</exception>
    /// <remarks>When the document is a layer of a <see cref="TokenSet"/>, an applied edit updates the set at once and raises its events, after the document's lock is released.</remarks>
    public TokenEditResult SetValue(string path, TokenFontWeight value) => SetTyped(path, "fontWeight", value, TypedJson.Of(value));

    /// <summary>Sets a <c>fontFamily</c> token's value: one name as a string, several as an array, rewriting only what changes.</summary>
    /// <param name="path">The token's dot path, such as <c>typography.body</c>. Case-sensitive.</param>
    /// <param name="value">The new value.</param>
    /// <returns>
    /// The result, as for <see cref="SetValue(string, TokenDimension)"/> with the type read as <c>fontFamily</c>; also
    /// refused when a name holds an unpaired surrogate (<see cref="TokenErrorKind.InvalidUtf8"/>).
    /// </returns>
    /// <exception cref="ArgumentNullException"><paramref name="path"/> is <see langword="null"/>.</exception>
    /// <exception cref="ArgumentException"><paramref name="value"/> is the default, which has no names.</exception>
    /// <remarks>When the document is a layer of a <see cref="TokenSet"/>, an applied edit updates the set at once and raises its events, after the document's lock is released.</remarks>
    public TokenEditResult SetValue(string path, TokenFontFamily value) => SetTyped(path, "fontFamily", value, TypedJson.Of(value));

    /// <summary>Sets a <c>cubicBezier</c> token's value, rewriting only the coordinates that change.</summary>
    /// <param name="path">The token's dot path, such as <c>motion.standard</c>. Case-sensitive.</param>
    /// <param name="value">The new value.</param>
    /// <returns>The result, as for <see cref="SetValue(string, TokenDimension)"/> with the type read as <c>cubicBezier</c>.</returns>
    /// <exception cref="ArgumentNullException"><paramref name="path"/> is <see langword="null"/>.</exception>
    /// <remarks>When the document is a layer of a <see cref="TokenSet"/>, an applied edit updates the set at once and raises its events, after the document's lock is released.</remarks>
    public TokenEditResult SetValue(string path, TokenCubicBezier value) => SetTyped(path, "cubicBezier", value, TypedJson.Of(value));

    /// <summary>Sets a <c>strokeStyle</c> token's value, rewriting only the parts that change.</summary>
    /// <param name="path">The token's dot path, such as <c>border.style</c>. Case-sensitive.</param>
    /// <param name="value">The new value.</param>
    /// <returns>The result, as for <see cref="SetValue(string, TokenDimension)"/> with the type read as <c>strokeStyle</c>.</returns>
    /// <exception cref="ArgumentNullException"><paramref name="path"/> is <see langword="null"/>.</exception>
    /// <remarks>When the document is a layer of a <see cref="TokenSet"/>, an applied edit updates the set at once and raises its events, after the document's lock is released.</remarks>
    public TokenEditResult SetValue(string path, TokenStrokeStyle value) => SetTyped(path, "strokeStyle", value, TypedJson.Of(value));

    /// <summary>Sets a <c>border</c> token's value, rewriting only the sub-values that change; an alias sub-value that resolves to the new value is kept.</summary>
    /// <param name="path">The token's dot path, such as <c>card.outline</c>. Case-sensitive.</param>
    /// <param name="value">The new value.</param>
    /// <returns>The result, as for <see cref="SetValue(string, TokenDimension)"/> with the type read as <c>border</c>.</returns>
    /// <exception cref="ArgumentNullException"><paramref name="path"/> is <see langword="null"/>.</exception>
    /// <remarks>When the document is a layer of a <see cref="TokenSet"/>, an applied edit updates the set at once and raises its events, after the document's lock is released.</remarks>
    public TokenEditResult SetValue(string path, TokenBorder value) => SetTyped(path, "border", value, TypedJson.Of(value));

    /// <summary>Sets a <c>transition</c> token's value, rewriting only the sub-values that change.</summary>
    /// <param name="path">The token's dot path, such as <c>motion.enter</c>. Case-sensitive.</param>
    /// <param name="value">The new value.</param>
    /// <returns>The result, as for <see cref="SetValue(string, TokenDimension)"/> with the type read as <c>transition</c>.</returns>
    /// <exception cref="ArgumentNullException"><paramref name="path"/> is <see langword="null"/>.</exception>
    /// <remarks>When the document is a layer of a <see cref="TokenSet"/>, an applied edit updates the set at once and raises its events, after the document's lock is released.</remarks>
    public TokenEditResult SetValue(string path, TokenTransition value) => SetTyped(path, "transition", value, TypedJson.Of(value));

    /// <summary>
    /// Sets a <c>shadow</c> token's value, rewriting only the sub-values that change. One shadow is written as a single
    /// object when the current value is one, else as an array.
    /// </summary>
    /// <param name="path">The token's dot path, such as <c>elevation.raised</c>. Case-sensitive.</param>
    /// <param name="value">The new value.</param>
    /// <returns>The result, as for <see cref="SetValue(string, TokenDimension)"/> with the type read as <c>shadow</c>.</returns>
    /// <exception cref="ArgumentNullException"><paramref name="path"/> is <see langword="null"/>.</exception>
    /// <exception cref="ArgumentException"><paramref name="value"/> is the default, which has no shadows.</exception>
    /// <remarks>When the document is a layer of a <see cref="TokenSet"/>, an applied edit updates the set at once and raises its events, after the document's lock is released.</remarks>
    public TokenEditResult SetValue(string path, TokenShadow value) => SetTyped(path, "shadow", value, null);

    /// <summary>Sets a <c>gradient</c> token's value, rewriting only the stops and parts that change.</summary>
    /// <param name="path">The token's dot path, such as <c>brand.fade</c>. Case-sensitive.</param>
    /// <param name="value">The new value.</param>
    /// <returns>The result, as for <see cref="SetValue(string, TokenDimension)"/> with the type read as <c>gradient</c>.</returns>
    /// <exception cref="ArgumentNullException"><paramref name="path"/> is <see langword="null"/>.</exception>
    /// <exception cref="ArgumentException"><paramref name="value"/> is the default, which has no stops.</exception>
    /// <remarks>When the document is a layer of a <see cref="TokenSet"/>, an applied edit updates the set at once and raises its events, after the document's lock is released.</remarks>
    public TokenEditResult SetValue(string path, TokenGradient value) => SetTyped(path, "gradient", value, TypedJson.Of(value));

    /// <summary>Sets a <c>typography</c> token's value, rewriting only the sub-values that change.</summary>
    /// <param name="path">The token's dot path, such as <c>text.body</c>. Case-sensitive.</param>
    /// <param name="value">The new value.</param>
    /// <returns>
    /// The result, as for <see cref="SetValue(string, TokenDimension)"/> with the type read as <c>typography</c>; also
    /// refused when a font name holds an unpaired surrogate (<see cref="TokenErrorKind.InvalidUtf8"/>).
    /// </returns>
    /// <exception cref="ArgumentNullException"><paramref name="path"/> is <see langword="null"/>.</exception>
    /// <exception cref="ArgumentException"><paramref name="value"/> is the default, which no file can hold.</exception>
    /// <remarks>When the document is a layer of a <see cref="TokenSet"/>, an applied edit updates the set at once and raises its events, after the document's lock is released.</remarks>
    public TokenEditResult SetValue(string path, TokenTypography value) => SetTyped(path, "typography", value, TypedJson.Of(value));

    private TokenEditResult SetTyped<T>(string path, string type, T value, TypedJson.Node? json)
        where T : struct, IEquatable<T>
    {
        ArgumentNullException.ThrowIfNull(path);
        TypedJson.CheckWritable(value);
        using (EnterEdit())
        {
            var current = state;
            var refusal = FindValue(current, path, out var token, out var member) ?? CheckValueType(current, path, token!, member!, type);
            if (refusal is not null)
            {
                return TokenEditResult.Refused(refusal);
            }

            var span = member!.ValueSpan;

            // The current resolved value, where the token has one of this type: an equal value changes nothing, and a
            // reference inside the value that resolves to the new part is kept.
            T? now = null;
            var isHex = value is TokenColor && TypedJson.IsHexString(current.Source, span, member.ValueKind);
            var views = new CheckViews(this, current, current);
            if (views.Before.TryGet(path, out var resolved) && !resolved.IsBroken && resolved.Typed is T typed)
            {
                // A color given an explicit form other than the one written changes form even at an equal value.
                if (typed.Equals(value) && !(value is TokenColor && json is not null && json is TypedJson.Scalar != isHex))
                {
                    return TokenEditResult.Success;
                }

                now = typed;
            }

            // A shadow keeps the current single-object or array form.
            var isArray = member.ValueKind == RawValueKind.Array;
            // A color keeps a hex string form.
            json ??= value switch
            {
                TokenShadow shadow => TypedJson.Of(shadow, asArray: isArray || shadow.Shadows.Count != 1),
                TokenColor color => TypedJson.Of(color, hex: isHex),
                _ => null,
            };
            if (isHex)
            {
                // A hex string keeps the letter case it was written in.
                json = TypedJson.InHexCaseOf(current.Source, span, json!);
            }

            var before = now is { } old ? TypedJson.OfAny(old, isArray) : null;
            if (json!.HasInvalidString)
            {
                return Refuse(current, TokenErrorKind.InvalidUtf8, path, $"A name set on '{Excerpt.Of(path)}' holds an unpaired surrogate, which JSON text cannot carry.", span.Start);
            }

            var splices = new List<Splice>();
            TypedJson.Diff(current.Source, span, member.ValueKind, before, json, splices);
            if (splices.Count == 0)
            {
                return TokenEditResult.Success;
            }

            splices.Sort((a, b) => a.Span.Start.CompareTo(b.Span.Start));
            return Apply(path, current, splices, checks => VerifyValueEdit(checks, path, span.Start), resolves: true);
        }
    }
}
