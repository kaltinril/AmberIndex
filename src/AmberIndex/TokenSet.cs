using System;
using System.Collections.Generic;
using System.Collections.ObjectModel;
using System.Diagnostics.CodeAnalysis;
using System.Threading;
using AmberIndex.Internal;
using AmberIndex.Reading;
using AmberIndex.Resolving;

namespace AmberIndex;

/// <summary>
/// An ordered stack of token documents (override layers), merged as the DTCG Resolver Module 2025.10 merges sources: in
/// order, the most recent occurrence of a path wins, the merged result behaves as one document, and aliases,
/// <c>$ref</c> pointers and <c>$extends</c> resolve only after the merge. Tokens are read by dot path.
/// </summary>
/// <remarks>
/// <para>
/// A token that a new state leaves in error keeps the value it had before (its last good value) for every read, while
/// <see cref="Errors"/> lists the error.
/// </para>
/// <para>
/// Threading. Reads (<c>Get*</c>, <c>TryGet*</c>, <see cref="TryGetInfo(string, out TokenInfo?)"/>, <see cref="GetTokens()"/>,
/// <see cref="Errors"/>, <see cref="Layers"/>, a handle's <c>Value</c> and <c>State</c>) take no lock and are safe from any
/// thread, also while another thread changes the set: each reads one whole, immutable state. Two separate reads may
/// straddle a change; a handle's <c>State</c> gives its value and error from one state. Changes (<c>AddLayer</c>,
/// <c>RemoveLayer</c>, <c>SetLayers</c>, <c>MoveLayer</c>, <c>Reload</c>, <see cref="ApplyPendingChanges"/>, creating a
/// handle, and an edit to a document in the set) are serialized by one lock per set, build the next state off to the side
/// and publish it with one write. Their events fire on the thread that made the change, after the state is published and
/// the lock released, so a handler may read or change the set, and a change a handler makes delivers its events after the
/// current change's. Changes from two threads may deliver their events out of order, and each event's <c>Generation</c>
/// tells which is newer. An edit's events fire on the thread of whichever change first publishes the edit to the set:
/// normally the editing thread, but a change another thread makes in between publishes it too. The set starts no thread, timer or task; a
/// <see cref="TokenFileWatcher"/>'s thread only flags layers for the next <see cref="ApplyPendingChanges"/>.
/// </para>
/// </remarks>
public sealed partial class TokenSet
{
    private const string NumberType = "number";

    private readonly object layerLock = new();
    private volatile Snapshot snapshot = Snapshot.Empty;

    /// <summary>Gets the documents in the stack, in order: a later one overrides an earlier one. The list is read-only.</summary>
    public IReadOnlyList<TokenDocument> Layers => snapshot.Layers;

    // The layers of the current state, for an edit to one of them to be checked against the others.
    internal TokenDocument[] LayerDocuments => snapshot.Documents;

    // Held by every writer of the set: layer changes, renames and moves, and an edit to one of its layers, which takes it
    // before that document's edit lock (TokenDocument.EnterEdit), the same order Relocate uses.
    internal object LayerLock => layerLock;

    /// <summary>
    /// Gets every problem in the set: each layer's load errors (<see cref="TokenDocument.Errors"/>) and what resolving
    /// the merged layers finds (types, aliases, pointers, <c>$extends</c>), ordered by layer, then line and column. Each
    /// names its <see cref="TokenError.LayerIndex"/> and <see cref="TokenError.Document"/>; its line and column count in
    /// the version of that document the set resolved. Empty when there are none.
    /// </summary>
    public IReadOnlyList<TokenError> Errors => snapshot.Errors;

    /// <summary>
    /// Adds a document on top of the stack, so it overrides every layer below it, and resolves the set again, raising
    /// <see cref="Changed"/>, the handles' events and <see cref="ErrorsChanged"/> for what changed.
    /// </summary>
    /// <param name="document">The document; one that could not be read adds its error and no tokens.</param>
    /// <exception cref="ArgumentNullException"><paramref name="document"/> is <see langword="null"/>.</exception>
    /// <exception cref="ArgumentException"><paramref name="document"/> is already a layer of this set.</exception>
    /// <exception cref="InvalidOperationException"><paramref name="document"/> is a layer of another set; a document belongs to at most one set at a time.</exception>
    /// <remarks>
    /// The set resolves the document's current version, and an edit applied to it afterwards updates the set at once and
    /// raises its events. <see cref="RemoveLayer(int)"/> and <see cref="SetLayers(IEnumerable{TokenDocument})"/> free a
    /// document for another set.
    /// </remarks>
    public void AddLayer(TokenDocument document)
    {
        ArgumentNullException.ThrowIfNull(document);
        PendingEvents events;
        lock (layerLock)
        {
            var owner = document.Join(this);
            if (ReferenceEquals(owner, this))
            {
                throw new ArgumentException("The document is already a layer of this token set.", nameof(document));
            }

            if (owner is not null)
            {
                throw new InvalidOperationException("The document is a layer of another token set; a document belongs to at most one set at a time.");
            }

            var current = snapshot;
            var documents = new TokenDocument[current.Documents.Length + 1];
            Array.Copy(current.Documents, documents, current.Documents.Length);
            documents[current.Documents.Length] = document;
            var failures = new TokenError?[documents.Length];
            Array.Copy(current.ReadFailures, failures, current.ReadFailures.Length);
            events = Commit(documents, failures);
        }

        events.Raise();
    }

    /// <summary>Reads a <c>number</c> token's value as a <see cref="double"/>.</summary>
    /// <param name="path">The dot path, such as <c>Enemy.Speed</c>.</param>
    /// <returns>The value; for a token in error that had a good value before, that last good value.</returns>
    /// <exception cref="ArgumentNullException"><paramref name="path"/> is <see langword="null"/>.</exception>
    /// <exception cref="KeyNotFoundException">No token has the path; a group's path included.</exception>
    /// <exception cref="InvalidOperationException">The token is not a <c>number</c>, or it is in error and never had a good value.</exception>
    public double GetDouble(string path) => Number(path);

    /// <inheritdoc cref="GetDouble(string)"/>
    public double GetDouble(TokenPath path) => Number(path.Text);

    /// <summary>Tries to read a <c>number</c> token's value as a <see cref="double"/>.</summary>
    /// <param name="path">The dot path, such as <c>Enemy.Speed</c>.</param>
    /// <param name="value">The value (for a token in error, its last good value), or 0 when the method returns false.</param>
    /// <returns>False when no token has the path, or it is not a <c>number</c>, or it is in error and never had a good value.</returns>
    /// <exception cref="ArgumentNullException"><paramref name="path"/> is <see langword="null"/>.</exception>
    public bool TryGetDouble(string path, out double value)
    {
        ArgumentNullException.ThrowIfNull(path);
        if (snapshot.Find(path)?.Token is { } token && TryValue(token, out var kind, out var number, out _, out _) && kind == TokenValueKind.Number)
        {
            value = number;
            return true;
        }

        value = 0;
        return false;
    }

    /// <inheritdoc cref="TryGetDouble(string, out double)"/>
    public bool TryGetDouble(TokenPath path, out double value) => TryGetDouble(path.Text, out value);

    /// <summary>Reads a <c>number</c> token's value as a <see cref="float"/>, rounded to the nearest one.</summary>
    /// <param name="path">The dot path, such as <c>Enemy.Speed</c>.</param>
    /// <returns>The value; for a token in error that had a good value before, that last good value.</returns>
    /// <exception cref="ArgumentNullException"><paramref name="path"/> is <see langword="null"/>.</exception>
    /// <exception cref="KeyNotFoundException">No token has the path; a group's path included.</exception>
    /// <exception cref="InvalidOperationException">The token is not a <c>number</c>, or it is in error and never had a good value.</exception>
    /// <exception cref="FormatException">The number is beyond the finite range of <see cref="float"/>.</exception>
    public float GetSingle(string path)
    {
        var single = (float)Number(path);
        return float.IsInfinity(single)
            ? throw new FormatException($"The number '{Excerpt.Of(path)}' is beyond the range of a float; read it with GetDouble.")
            : single;
    }

    /// <inheritdoc cref="GetSingle(string)"/>
    public float GetSingle(TokenPath path) => GetSingle(path.Text);

    /// <summary>Tries to read a <c>number</c> token's value as a <see cref="float"/>, rounded to the nearest one.</summary>
    /// <param name="path">The dot path, such as <c>Enemy.Speed</c>.</param>
    /// <param name="value">The value (for a token in error, its last good value), or 0 when the method returns false.</param>
    /// <returns>False when no token has the path, it is not a <c>number</c>, it is in error with no good value, or it is beyond <see cref="float"/>.</returns>
    /// <exception cref="ArgumentNullException"><paramref name="path"/> is <see langword="null"/>.</exception>
    public bool TryGetSingle(string path, out float value)
    {
        if (TryGetDouble(path, out var number) && !float.IsInfinity((float)number))
        {
            value = (float)number;
            return true;
        }

        value = 0;
        return false;
    }

    /// <inheritdoc cref="TryGetSingle(string, out float)"/>
    public bool TryGetSingle(TokenPath path, out float value) => TryGetSingle(path.Text, out value);

    /// <summary>Reads a <c>number</c> token's value as an <see cref="int"/>; never truncates.</summary>
    /// <param name="path">The dot path, such as <c>Enemy.Speed</c>.</param>
    /// <returns>The value; for a token in error that had a good value before, that last good value.</returns>
    /// <exception cref="ArgumentNullException"><paramref name="path"/> is <see langword="null"/>.</exception>
    /// <exception cref="KeyNotFoundException">No token has the path; a group's path included.</exception>
    /// <exception cref="InvalidOperationException">The token is not a <c>number</c>, or it is in error and never had a good value.</exception>
    /// <exception cref="FormatException">The number is not a whole number, or is beyond the range of <see cref="int"/>.</exception>
    public int GetInt32(string path)
    {
        var number = Number(path);
        return IsInt32(number)
            ? (int)number
            : throw new FormatException($"The number '{Excerpt.Of(path)}' is not a whole number within the range of an int; read it with GetDouble.");
    }

    /// <inheritdoc cref="GetInt32(string)"/>
    public int GetInt32(TokenPath path) => GetInt32(path.Text);

    /// <summary>Tries to read a <c>number</c> token's value as an <see cref="int"/>; never truncates.</summary>
    /// <param name="path">The dot path, such as <c>Enemy.Speed</c>.</param>
    /// <param name="value">The value (for a token in error, its last good value), or 0 when the method returns false.</param>
    /// <returns>False when no token has the path, it is not a <c>number</c>, it is in error with no good value, or it is no whole <see cref="int"/>.</returns>
    /// <exception cref="ArgumentNullException"><paramref name="path"/> is <see langword="null"/>.</exception>
    public bool TryGetInt32(string path, out int value)
    {
        if (TryGetDouble(path, out var number) && IsInt32(number))
        {
            value = (int)number;
            return true;
        }

        value = 0;
        return false;
    }

    /// <inheritdoc cref="TryGetInt32(string, out int)"/>
    public bool TryGetInt32(TokenPath path, out int value) => TryGetInt32(path.Text, out value);

    /// <summary>Reads a <c>dimension</c> token's value (spec 8.2): its number and unit as written.</summary>
    /// <param name="path">The dot path, such as <c>spacing.small</c>.</param>
    /// <returns>The value; for a token in error that had a good value before, that last good value.</returns>
    /// <exception cref="ArgumentNullException"><paramref name="path"/> is <see langword="null"/>.</exception>
    /// <exception cref="KeyNotFoundException">No token has the path; a group's path included.</exception>
    /// <exception cref="InvalidOperationException">
    /// The token is not a <c>dimension</c>, its value is kept raw (such as a unit other than <c>px</c> and <c>rem</c>,
    /// <see cref="TokenErrorKind.UnknownUnit"/>), or it is in error and never had a good value.
    /// </exception>
    public TokenDimension GetDimension(string path) => Typed<TokenDimension>(path, TokenValueKind.Dimension);

    /// <inheritdoc cref="GetDimension(string)"/>
    public TokenDimension GetDimension(TokenPath path) => GetDimension(path.Text);

    /// <summary>Tries to read a <c>dimension</c> token's value (spec 8.2).</summary>
    /// <param name="path">The dot path, such as <c>spacing.small</c>.</param>
    /// <param name="value">The value (for a token in error, its last good value), or the default when the method returns false.</param>
    /// <returns>False when no token has the path, it is not a <c>dimension</c>, its value is kept raw, or it is in error and never had a good value.</returns>
    /// <exception cref="ArgumentNullException"><paramref name="path"/> is <see langword="null"/>.</exception>
    public bool TryGetDimension(string path, out TokenDimension value) => TryTyped(path, TokenValueKind.Dimension, out value);

    /// <inheritdoc cref="TryGetDimension(string, out TokenDimension)"/>
    public bool TryGetDimension(TokenPath path, out TokenDimension value) => TryGetDimension(path.Text, out value);

    /// <summary>Reads a <c>duration</c> token's value (spec 8.5): its number and unit as written; <see cref="TokenDuration.ToTimeSpan"/> converts it.</summary>
    /// <param name="path">The dot path, such as <c>motion.fast</c>.</param>
    /// <returns>The value; for a token in error that had a good value before, that last good value.</returns>
    /// <exception cref="ArgumentNullException"><paramref name="path"/> is <see langword="null"/>.</exception>
    /// <exception cref="KeyNotFoundException">No token has the path; a group's path included.</exception>
    /// <exception cref="InvalidOperationException">
    /// The token is not a <c>duration</c>, its value is kept raw (such as a unit other than <c>ms</c> and <c>s</c>,
    /// <see cref="TokenErrorKind.UnknownUnit"/>), or it is in error and never had a good value.
    /// </exception>
    public TokenDuration GetDuration(string path) => Typed<TokenDuration>(path, TokenValueKind.Duration);

    /// <inheritdoc cref="GetDuration(string)"/>
    public TokenDuration GetDuration(TokenPath path) => GetDuration(path.Text);

    /// <summary>Tries to read a <c>duration</c> token's value (spec 8.5).</summary>
    /// <param name="path">The dot path, such as <c>motion.fast</c>.</param>
    /// <param name="value">The value (for a token in error, its last good value), or the default when the method returns false.</param>
    /// <returns>False when no token has the path, it is not a <c>duration</c>, its value is kept raw, or it is in error and never had a good value.</returns>
    /// <exception cref="ArgumentNullException"><paramref name="path"/> is <see langword="null"/>.</exception>
    public bool TryGetDuration(string path, out TokenDuration value) => TryTyped(path, TokenValueKind.Duration, out value);

    /// <inheritdoc cref="TryGetDuration(string, out TokenDuration)"/>
    public bool TryGetDuration(TokenPath path, out TokenDuration value) => TryGetDuration(path.Text, out value);

    /// <summary>Reads a <c>fontWeight</c> token's value (spec 8.4): a number from 1 to 1000, or one of the spec's names with the number it maps to and the name as written.</summary>
    /// <param name="path">The dot path, such as <c>typography.bold</c>.</param>
    /// <returns>The value; for a token in error that had a good value before, that last good value.</returns>
    /// <exception cref="ArgumentNullException"><paramref name="path"/> is <see langword="null"/>.</exception>
    /// <exception cref="KeyNotFoundException">No token has the path; a group's path included.</exception>
    /// <exception cref="InvalidOperationException">
    /// The token is not a <c>fontWeight</c>, or it is in error and never had a good value.
    /// </exception>
    public TokenFontWeight GetFontWeight(string path) => Typed<TokenFontWeight>(path, TokenValueKind.FontWeight);

    /// <inheritdoc cref="GetFontWeight(string)"/>
    public TokenFontWeight GetFontWeight(TokenPath path) => GetFontWeight(path.Text);

    /// <summary>Tries to read a <c>fontWeight</c> token's value (spec 8.4).</summary>
    /// <param name="path">The dot path, such as <c>typography.bold</c>.</param>
    /// <param name="value">The value (for a token in error, its last good value), or the default when the method returns false.</param>
    /// <returns>False when no token has the path, it is not a <c>fontWeight</c>, or it is in error and never had a good value.</returns>
    /// <exception cref="ArgumentNullException"><paramref name="path"/> is <see langword="null"/>.</exception>
    public bool TryGetFontWeight(string path, out TokenFontWeight value) => TryTyped(path, TokenValueKind.FontWeight, out value);

    /// <inheritdoc cref="TryGetFontWeight(string, out TokenFontWeight)"/>
    public bool TryGetFontWeight(TokenPath path, out TokenFontWeight value) => TryGetFontWeight(path.Text, out value);

    /// <summary>Reads a <c>fontFamily</c> token's value (spec 8.3): its font names, most preferred first; a single string is a one-name family.</summary>
    /// <param name="path">The dot path, such as <c>typography.body</c>.</param>
    /// <returns>The value; for a token in error that had a good value before, that last good value.</returns>
    /// <exception cref="ArgumentNullException"><paramref name="path"/> is <see langword="null"/>.</exception>
    /// <exception cref="KeyNotFoundException">No token has the path; a group's path included.</exception>
    /// <exception cref="InvalidOperationException">
    /// The token is not a <c>fontFamily</c>, or it is in error and never had a good value.
    /// </exception>
    public TokenFontFamily GetFontFamily(string path) => Typed<TokenFontFamily>(path, TokenValueKind.FontFamily);

    /// <inheritdoc cref="GetFontFamily(string)"/>
    public TokenFontFamily GetFontFamily(TokenPath path) => GetFontFamily(path.Text);

    /// <summary>Tries to read a <c>fontFamily</c> token's value (spec 8.3).</summary>
    /// <param name="path">The dot path, such as <c>typography.body</c>.</param>
    /// <param name="value">The value (for a token in error, its last good value), or the default when the method returns false.</param>
    /// <returns>False when no token has the path, it is not a <c>fontFamily</c>, or it is in error and never had a good value.</returns>
    /// <exception cref="ArgumentNullException"><paramref name="path"/> is <see langword="null"/>.</exception>
    public bool TryGetFontFamily(string path, out TokenFontFamily value) => TryTyped(path, TokenValueKind.FontFamily, out value);

    /// <inheritdoc cref="TryGetFontFamily(string, out TokenFontFamily)"/>
    public bool TryGetFontFamily(TokenPath path, out TokenFontFamily value) => TryGetFontFamily(path.Text, out value);

    /// <summary>Reads a <c>color</c> token's value (spec 8.1): its color space, components (null for none), alpha and hex fallback as written.</summary>
    /// <param name="path">The dot path, such as <c>brand.primary</c>.</param>
    /// <returns>The value; for a token in error that had a good value before, that last good value.</returns>
    /// <exception cref="ArgumentNullException"><paramref name="path"/> is <see langword="null"/>.</exception>
    /// <exception cref="KeyNotFoundException">No token has the path; a group's path included.</exception>
    /// <exception cref="InvalidOperationException">
    /// The token is not a <c>color</c>, its value is kept raw (a <c>colorSpace</c> the Color Module does not list, <see cref="TokenErrorKind.UnknownColorSpace"/>), or it is in error and never had a good value.
    /// </exception>
    public TokenColor GetColor(string path) => Typed<TokenColor>(path, TokenValueKind.Color);

    /// <inheritdoc cref="GetColor(string)"/>
    public TokenColor GetColor(TokenPath path) => GetColor(path.Text);

    /// <summary>Tries to read a <c>color</c> token's value (spec 8.1).</summary>
    /// <param name="path">The dot path, such as <c>brand.primary</c>.</param>
    /// <param name="value">The value (for a token in error, its last good value), or the default when the method returns false.</param>
    /// <returns>False when no token has the path, it is not a <c>color</c>, its value is kept raw, or it is in error and never had a good value.</returns>
    /// <exception cref="ArgumentNullException"><paramref name="path"/> is <see langword="null"/>.</exception>
    public bool TryGetColor(string path, out TokenColor value) => TryTyped(path, TokenValueKind.Color, out value);

    /// <inheritdoc cref="TryGetColor(string, out TokenColor)"/>
    public bool TryGetColor(TokenPath path, out TokenColor value) => TryGetColor(path.Text, out value);

    /// <summary>Reads a <c>cubicBezier</c> token's value (spec 8.6): its four control-point coordinates, the x coordinates in [0, 1].</summary>
    /// <param name="path">The dot path, such as <c>motion.standard</c>.</param>
    /// <returns>The value; for a token in error that had a good value before, that last good value.</returns>
    /// <exception cref="ArgumentNullException"><paramref name="path"/> is <see langword="null"/>.</exception>
    /// <exception cref="KeyNotFoundException">No token has the path; a group's path included.</exception>
    /// <exception cref="InvalidOperationException">
    /// The token is not a <c>cubicBezier</c>, or it is in error and never had a good value.
    /// </exception>
    public TokenCubicBezier GetCubicBezier(string path) => Typed<TokenCubicBezier>(path, TokenValueKind.CubicBezier);

    /// <inheritdoc cref="GetCubicBezier(string)"/>
    public TokenCubicBezier GetCubicBezier(TokenPath path) => GetCubicBezier(path.Text);

    /// <summary>Tries to read a <c>cubicBezier</c> token's value (spec 8.6).</summary>
    /// <param name="path">The dot path, such as <c>motion.standard</c>.</param>
    /// <param name="value">The value (for a token in error, its last good value), or the default when the method returns false.</param>
    /// <returns>False when no token has the path, it is not a <c>cubicBezier</c>, or it is in error and never had a good value.</returns>
    /// <exception cref="ArgumentNullException"><paramref name="path"/> is <see langword="null"/>.</exception>
    public bool TryGetCubicBezier(string path, out TokenCubicBezier value) => TryTyped(path, TokenValueKind.CubicBezier, out value);

    /// <inheritdoc cref="TryGetCubicBezier(string, out TokenCubicBezier)"/>
    public bool TryGetCubicBezier(TokenPath path, out TokenCubicBezier value) => TryGetCubicBezier(path.Text, out value);

    /// <summary>Reads a <c>strokeStyle</c> token's value (spec 9.3): a keyword, or a dash pattern of dimensions with a line cap.</summary>
    /// <param name="path">The dot path, such as <c>border.style</c>.</param>
    /// <returns>The value; for a token in error that had a good value before, that last good value.</returns>
    /// <exception cref="ArgumentNullException"><paramref name="path"/> is <see langword="null"/>.</exception>
    /// <exception cref="KeyNotFoundException">No token has the path; a group's path included.</exception>
    /// <exception cref="InvalidOperationException">
    /// The token is not a <c>strokeStyle</c>, its value is kept raw (a sub-value in the string form used before the 2025.10 format), or it is in error and never had a good value.
    /// </exception>
    public TokenStrokeStyle GetStrokeStyle(string path) => Typed<TokenStrokeStyle>(path, TokenValueKind.StrokeStyle);

    /// <inheritdoc cref="GetStrokeStyle(string)"/>
    public TokenStrokeStyle GetStrokeStyle(TokenPath path) => GetStrokeStyle(path.Text);

    /// <summary>Tries to read a <c>strokeStyle</c> token's value (spec 9.3).</summary>
    /// <param name="path">The dot path, such as <c>border.style</c>.</param>
    /// <param name="value">The value (for a token in error, its last good value), or the default when the method returns false.</param>
    /// <returns>False when no token has the path, it is not a <c>strokeStyle</c>, its value is kept raw, or it is in error and never had a good value.</returns>
    /// <exception cref="ArgumentNullException"><paramref name="path"/> is <see langword="null"/>.</exception>
    public bool TryGetStrokeStyle(string path, out TokenStrokeStyle value) => TryTyped(path, TokenValueKind.StrokeStyle, out value);

    /// <inheritdoc cref="TryGetStrokeStyle(string, out TokenStrokeStyle)"/>
    public bool TryGetStrokeStyle(TokenPath path, out TokenStrokeStyle value) => TryGetStrokeStyle(path.Text, out value);

    /// <summary>Reads a <c>border</c> token's value (spec 9.4): its color, width and stroke style, with aliases and references inside it substituted.</summary>
    /// <param name="path">The dot path, such as <c>card.outline</c>.</param>
    /// <returns>The value; for a token in error that had a good value before, that last good value.</returns>
    /// <exception cref="ArgumentNullException"><paramref name="path"/> is <see langword="null"/>.</exception>
    /// <exception cref="KeyNotFoundException">No token has the path; a group's path included.</exception>
    /// <exception cref="InvalidOperationException">
    /// The token is not a <c>border</c>, its value is kept raw (a sub-value in the string form used before the 2025.10 format), or it is in error and never had a good value.
    /// </exception>
    public TokenBorder GetBorder(string path) => Typed<TokenBorder>(path, TokenValueKind.Border);

    /// <inheritdoc cref="GetBorder(string)"/>
    public TokenBorder GetBorder(TokenPath path) => GetBorder(path.Text);

    /// <summary>Tries to read a <c>border</c> token's value (spec 9.4).</summary>
    /// <param name="path">The dot path, such as <c>card.outline</c>.</param>
    /// <param name="value">The value (for a token in error, its last good value), or the default when the method returns false.</param>
    /// <returns>False when no token has the path, it is not a <c>border</c>, its value is kept raw, or it is in error and never had a good value.</returns>
    /// <exception cref="ArgumentNullException"><paramref name="path"/> is <see langword="null"/>.</exception>
    public bool TryGetBorder(string path, out TokenBorder value) => TryTyped(path, TokenValueKind.Border, out value);

    /// <inheritdoc cref="TryGetBorder(string, out TokenBorder)"/>
    public bool TryGetBorder(TokenPath path, out TokenBorder value) => TryGetBorder(path.Text, out value);

    /// <summary>Reads a <c>transition</c> token's value (spec 9.5): its duration, delay and timing function, with aliases and references inside it substituted.</summary>
    /// <param name="path">The dot path, such as <c>motion.enter</c>.</param>
    /// <returns>The value; for a token in error that had a good value before, that last good value.</returns>
    /// <exception cref="ArgumentNullException"><paramref name="path"/> is <see langword="null"/>.</exception>
    /// <exception cref="KeyNotFoundException">No token has the path; a group's path included.</exception>
    /// <exception cref="InvalidOperationException">
    /// The token is not a <c>transition</c>, its value is kept raw (a sub-value in the string form used before the 2025.10 format), or it is in error and never had a good value.
    /// </exception>
    public TokenTransition GetTransition(string path) => Typed<TokenTransition>(path, TokenValueKind.Transition);

    /// <inheritdoc cref="GetTransition(string)"/>
    public TokenTransition GetTransition(TokenPath path) => GetTransition(path.Text);

    /// <summary>Tries to read a <c>transition</c> token's value (spec 9.5).</summary>
    /// <param name="path">The dot path, such as <c>motion.enter</c>.</param>
    /// <param name="value">The value (for a token in error, its last good value), or the default when the method returns false.</param>
    /// <returns>False when no token has the path, it is not a <c>transition</c>, its value is kept raw, or it is in error and never had a good value.</returns>
    /// <exception cref="ArgumentNullException"><paramref name="path"/> is <see langword="null"/>.</exception>
    public bool TryGetTransition(string path, out TokenTransition value) => TryTyped(path, TokenValueKind.Transition, out value);

    /// <inheritdoc cref="TryGetTransition(string, out TokenTransition)"/>
    public bool TryGetTransition(TokenPath path, out TokenTransition value) => TryGetTransition(path.Text, out value);

    /// <summary>Reads a <c>shadow</c> token's value (spec 9.6): one or more shadows, a single shadow object being a one-item shadow, with aliases and references inside it substituted.</summary>
    /// <param name="path">The dot path, such as <c>elevation.raised</c>.</param>
    /// <returns>The value; for a token in error that had a good value before, that last good value.</returns>
    /// <exception cref="ArgumentNullException"><paramref name="path"/> is <see langword="null"/>.</exception>
    /// <exception cref="KeyNotFoundException">No token has the path; a group's path included.</exception>
    /// <exception cref="InvalidOperationException">
    /// The token is not a <c>shadow</c>, its value is kept raw (a sub-value in the string form used before the 2025.10 format), or it is in error and never had a good value.
    /// </exception>
    public TokenShadow GetShadow(string path) => Typed<TokenShadow>(path, TokenValueKind.Shadow);

    /// <inheritdoc cref="GetShadow(string)"/>
    public TokenShadow GetShadow(TokenPath path) => GetShadow(path.Text);

    /// <summary>Tries to read a <c>shadow</c> token's value (spec 9.6).</summary>
    /// <param name="path">The dot path, such as <c>elevation.raised</c>.</param>
    /// <param name="value">The value (for a token in error, its last good value), or the default when the method returns false.</param>
    /// <returns>False when no token has the path, it is not a <c>shadow</c>, its value is kept raw, or it is in error and never had a good value.</returns>
    /// <exception cref="ArgumentNullException"><paramref name="path"/> is <see langword="null"/>.</exception>
    public bool TryGetShadow(string path, out TokenShadow value) => TryTyped(path, TokenValueKind.Shadow, out value);

    /// <inheritdoc cref="TryGetShadow(string, out TokenShadow)"/>
    public bool TryGetShadow(TokenPath path, out TokenShadow value) => TryGetShadow(path.Text, out value);

    /// <summary>Reads a <c>gradient</c> token's value (spec 9.7): its color stops in file order, positions clamped to [0, 1], with aliases and references inside it substituted.</summary>
    /// <param name="path">The dot path, such as <c>brand.fade</c>.</param>
    /// <returns>The value; for a token in error that had a good value before, that last good value.</returns>
    /// <exception cref="ArgumentNullException"><paramref name="path"/> is <see langword="null"/>.</exception>
    /// <exception cref="KeyNotFoundException">No token has the path; a group's path included.</exception>
    /// <exception cref="InvalidOperationException">
    /// The token is not a <c>gradient</c>, its value is kept raw (a sub-value in the string form used before the 2025.10 format), or it is in error and never had a good value.
    /// </exception>
    public TokenGradient GetGradient(string path) => Typed<TokenGradient>(path, TokenValueKind.Gradient);

    /// <inheritdoc cref="GetGradient(string)"/>
    public TokenGradient GetGradient(TokenPath path) => GetGradient(path.Text);

    /// <summary>Tries to read a <c>gradient</c> token's value (spec 9.7).</summary>
    /// <param name="path">The dot path, such as <c>brand.fade</c>.</param>
    /// <param name="value">The value (for a token in error, its last good value), or the default when the method returns false.</param>
    /// <returns>False when no token has the path, it is not a <c>gradient</c>, its value is kept raw, or it is in error and never had a good value.</returns>
    /// <exception cref="ArgumentNullException"><paramref name="path"/> is <see langword="null"/>.</exception>
    public bool TryGetGradient(string path, out TokenGradient value) => TryTyped(path, TokenValueKind.Gradient, out value);

    /// <inheritdoc cref="TryGetGradient(string, out TokenGradient)"/>
    public bool TryGetGradient(TokenPath path, out TokenGradient value) => TryGetGradient(path.Text, out value);

    /// <summary>Reads a <c>typography</c> token's value (spec 9.8): its font family, size, weight, letter spacing and line height, with aliases and references inside it substituted.</summary>
    /// <param name="path">The dot path, such as <c>text.body</c>.</param>
    /// <returns>The value; for a token in error that had a good value before, that last good value.</returns>
    /// <exception cref="ArgumentNullException"><paramref name="path"/> is <see langword="null"/>.</exception>
    /// <exception cref="KeyNotFoundException">No token has the path; a group's path included.</exception>
    /// <exception cref="InvalidOperationException">
    /// The token is not a <c>typography</c>, its value is kept raw (a sub-value in the string form used before the 2025.10 format), or it is in error and never had a good value.
    /// </exception>
    public TokenTypography GetTypography(string path) => Typed<TokenTypography>(path, TokenValueKind.Typography);

    /// <inheritdoc cref="GetTypography(string)"/>
    public TokenTypography GetTypography(TokenPath path) => GetTypography(path.Text);

    /// <summary>Tries to read a <c>typography</c> token's value (spec 9.8).</summary>
    /// <param name="path">The dot path, such as <c>text.body</c>.</param>
    /// <param name="value">The value (for a token in error, its last good value), or the default when the method returns false.</param>
    /// <returns>False when no token has the path, it is not a <c>typography</c>, its value is kept raw, or it is in error and never had a good value.</returns>
    /// <exception cref="ArgumentNullException"><paramref name="path"/> is <see langword="null"/>.</exception>
    public bool TryGetTypography(string path, out TokenTypography value) => TryTyped(path, TokenValueKind.Typography, out value);

    /// <inheritdoc cref="TryGetTypography(string, out TokenTypography)"/>
    public bool TryGetTypography(TokenPath path, out TokenTypography value) => TryGetTypography(path.Text, out value);

    /// <summary>
    /// Reads a token's value as written where it resolves, for any type: the end of its alias chain, or the place a
    /// <c>$ref</c> points to (spec 7.2.2, 7.3), with the token's type.
    /// </summary>
    /// <param name="path">The dot path, such as <c>color.accent.$root</c>.</param>
    /// <returns>The value; for a token in error that had a good value before, that last good value.</returns>
    /// <exception cref="ArgumentNullException"><paramref name="path"/> is <see langword="null"/>.</exception>
    /// <exception cref="KeyNotFoundException">No token has the path; a group's path included.</exception>
    /// <exception cref="InvalidOperationException">The token is in error and never had a good value.</exception>
    public RawTokenValue GetRaw(string path)
    {
        var current = snapshot;
        var token = current.Token(path);
        return TryValue(token, out _, out _, out _, out var raw) ? raw : throw current.InError(path, token);
    }

    /// <inheritdoc cref="GetRaw(string)"/>
    public RawTokenValue GetRaw(TokenPath path) => GetRaw(path.Text);

    /// <summary>Tries to read a token's value as written where it resolves, for any type.</summary>
    /// <param name="path">The dot path, such as <c>color.accent.$root</c>.</param>
    /// <param name="value">The value (for a token in error, its last good value), or the default when the method returns false.</param>
    /// <returns>False when no token has the path, or it is in error and never had a good value.</returns>
    /// <exception cref="ArgumentNullException"><paramref name="path"/> is <see langword="null"/>.</exception>
    public bool TryGetRaw(string path, out RawTokenValue value)
    {
        ArgumentNullException.ThrowIfNull(path);
        if (snapshot.Find(path)?.Token is { } token && TryValue(token, out _, out _, out _, out value))
        {
            return true;
        }

        value = default;
        return false;
    }

    /// <inheritdoc cref="TryGetRaw(string, out RawTokenValue)"/>
    public bool TryGetRaw(TokenPath path, out RawTokenValue value) => TryGetRaw(path.Text, out value);

    /// <summary>Tries to describe the token or group at a path, as the listing (<see cref="GetTokens()"/>) does.</summary>
    /// <param name="path">The dot path of a token or group.</param>
    /// <param name="info">The description, or <see langword="null"/> when the method returns false.</param>
    /// <returns>False when no token or group has the path.</returns>
    /// <exception cref="ArgumentNullException"><paramref name="path"/> is <see langword="null"/>.</exception>
    public bool TryGetInfo(string path, [NotNullWhen(true)] out TokenInfo? info)
    {
        ArgumentNullException.ThrowIfNull(path);
        var current = snapshot;
        info = current.Find(path) is { } entry ? current.Describe(entry) : null;
        return info is not null;
    }

    /// <inheritdoc cref="TryGetInfo(string, out TokenInfo?)"/>
    public bool TryGetInfo(TokenPath path, [NotNullWhen(true)] out TokenInfo? info) => TryGetInfo(path.Text, out info);

    /// <summary>
    /// Lists every token and group of the merged layers, for a picker or an editor's tree: each group before what it holds,
    /// in document order (the first layer's order, then the paths later layers add; an extending group's own members before
    /// those it inherits). The root group is not listed.
    /// </summary>
    public IReadOnlyList<TokenInfo> GetTokens() => snapshot.Listing;

    /// <summary>Lists the tokens whose determined type is <paramref name="type"/>, compared ordinally; groups are not listed.</summary>
    /// <param name="type">The type as written, such as <c>number</c>.</param>
    /// <exception cref="ArgumentNullException"><paramref name="type"/> is <see langword="null"/>.</exception>
    public IReadOnlyList<TokenInfo> GetTokens(string type)
    {
        ArgumentNullException.ThrowIfNull(type);
        var found = new List<TokenInfo>();
        foreach (var info in snapshot.Listing)
        {
            if (!info.IsGroup && string.Equals(info.Type, type, StringComparison.Ordinal))
            {
                found.Add(info);
            }
        }

        return found.AsReadOnly();
    }

    // The value a read returns: the token's own, or, while it is broken, the last good value a previous state had.
    /// <summary>
    /// Returns one group of the set, as the set's current state holds it, to read its tokens by name (<see cref="TokenScope"/>).
    /// </summary>
    /// <param name="path">The group's dot path; the empty string for the root group.</param>
    /// <returns>The scope; one that does not exist (<see cref="TokenScope.Exists"/> false) when no group has the path.</returns>
    /// <exception cref="ArgumentNullException"><paramref name="path"/> is <see langword="null"/>.</exception>
    public TokenScope Scope(string path)
    {
        ArgumentNullException.ThrowIfNull(path);
        var current = snapshot;
        var group = path.Length == 0 ? current.Root : current.Find(path)?.Group;
        return new TokenScope(current, group, group is null ? string.Empty : path);
    }

    // For TokenScope: a token's value with last good semantics, and the error at a path of a state.
    internal static bool TryRead(ResolvedToken token, out TokenValueKind kind, out double number, out object? typed, out RawTokenValue raw) =>
        TryValue(token, out kind, out number, out typed, out raw);

    internal static TokenError? ErrorAt(object state, string path) => ((Snapshot)state).ErrorAt(path);

    private static bool TryValue(ResolvedToken token, out TokenValueKind kind, out double number, out object? typed, out RawTokenValue raw)
    {
        if (!token.IsBroken)
        {
            raw = token.Value!.Value;

            // A value a Violation left raw: typed reads keep the last good value, the raw read returns this one.
            if (token.KeptRaw && token.LastGood is { } kept)
            {
                kind = kept.Kind;
                number = kept.Number;
                typed = kept.Typed;
                return true;
            }

            kind = token.Kind;
            number = token.Number;
            typed = token.Typed;
            return true;
        }

        if (token.LastGood is { } good)
        {
            kind = good.Kind;
            number = good.Number;
            typed = good.Typed;
            raw = good.Raw;
            return true;
        }

        kind = default;
        number = 0;
        typed = null;
        raw = default;
        return false;
    }

    // A typed read: the boxed value the set resolved, unboxed without allocating.
    private T Typed<T>(string path, TokenValueKind kind)
        where T : struct
    {
        var current = snapshot;
        var token = current.Token(path);
        if (TryValue(token, out var actual, out _, out var typed, out _) && actual == kind)
        {
            return (T)typed!;
        }

        var type = TypeName(kind);
        if (token.Type is { } tokenType && tokenType != type)
        {
            throw new InvalidOperationException($"The token '{Excerpt.Of(path)}' has the type '{Excerpt.Of(tokenType)}', not '{type}'.");
        }

        throw current.NotTyped(path, token, type);
    }

    private bool TryTyped<T>(string path, TokenValueKind kind, out T value)
        where T : struct
    {
        ArgumentNullException.ThrowIfNull(path);
        if (snapshot.Find(path)?.Token is { } token && TryValue(token, out var actual, out _, out var typed, out _) && actual == kind)
        {
            value = (T)typed!;
            return true;
        }

        value = default;
        return false;
    }

    private static string TypeName(TokenValueKind kind) => kind switch
    {
        TokenValueKind.Dimension => "dimension",
        TokenValueKind.Duration => "duration",
        TokenValueKind.FontWeight => "fontWeight",
        TokenValueKind.FontFamily => "fontFamily",
        TokenValueKind.Color => "color",
        TokenValueKind.CubicBezier => "cubicBezier",
        TokenValueKind.StrokeStyle => "strokeStyle",
        TokenValueKind.Border => "border",
        TokenValueKind.Transition => "transition",
        TokenValueKind.Shadow => "shadow",
        TokenValueKind.Gradient => "gradient",
        TokenValueKind.Typography => "typography",
        _ => NumberType,
    };

    private double Number(string path)
    {
        var current = snapshot;
        var token = current.Token(path);
        if (TryValue(token, out var kind, out var number, out _, out _) && kind == TokenValueKind.Number)
        {
            return number;
        }

        // The current token's type decides, not that of a last good value from before a type change.
        if (token.Type is { } type && type != NumberType)
        {
            throw new InvalidOperationException($"The token '{Excerpt.Of(path)}' has the type '{Excerpt.Of(type)}', not number.");
        }

        throw current.InError(path, token);
    }

    private static bool IsInt32(double number) =>
        number >= int.MinValue && number <= int.MaxValue && Math.Floor(number) == number;

    /// <summary>One state of the set: its layers, what resolving them found, and what is built from it on first use.</summary>
    private sealed class Snapshot
    {
        public static readonly Snapshot Empty = new([], [], [], [], TokenResolver.Resolve(Array.Empty<ResolveLayer>()), [], HandleTable.Empty, [], generation: 0);

        // Each layer's last content that read as JSON, resolved in its place while the document's current content does not
        // (B1: handles and queries keep that layer's values, in error); null for a layer never read.
        private readonly ResolveLayer?[] lastParsed;

        // For a layer resolved from its last parsed content: the entry Errors holds for its current content (MalformedJson
        // or the like), the error its tokens report; null for every other layer.
        private readonly TokenError?[] staleErrors;

        private readonly ResolvedTokens resolved;
        private IReadOnlyList<TokenInfo>? listing;
        private HashSet<object>? inError;

        private readonly IReadOnlyList<TokenError> baseErrors;
        private readonly TokenError[] handleErrors;

        private Snapshot(
            TokenDocument[] documents, TokenError?[] readFailures, ResolveLayer?[] lastParsed, TokenError?[] staleErrors, ResolvedTokens resolved,
            IReadOnlyList<TokenError> baseErrors, HandleTable handles, TokenError[] handleErrors, int generation)
        {
            this.lastParsed = lastParsed;
            this.staleErrors = staleErrors;
            Documents = documents;
            ReadFailures = readFailures;
            Layers = Array.AsReadOnly(documents);
            this.resolved = resolved;
            this.baseErrors = baseErrors;
            this.handleErrors = handleErrors;
            Errors = handleErrors.Length == 0 ? baseErrors : Combine(baseErrors, handleErrors);
            Handles = handles;
            Generation = generation;
        }

        // Each layer's read failure (ReadFailed), kept until the layer is read again; null for a layer read.
        public TokenError?[] ReadFailures { get; }

        public EffectiveGroup? Root => resolved.Root;

        // The state every live handle reads here (object model section 6).
        public HandleTable Handles { get; }

        // Grows by one with every change to the set's tokens, values or errors; a new handle alone does not change it.
        public int Generation { get; }

        public TokenDocument[] Documents { get; }

        public ReadOnlyCollection<TokenDocument> Layers { get; }

        public IReadOnlyList<TokenError> Errors { get; }

        public IReadOnlyList<TokenInfo> Listing
        {
            get
            {
                if (Volatile.Read(ref listing) is { } built)
                {
                    return built;
                }

                built = BuildListing();
                Volatile.Write(ref listing, built);
                return built;
            }
        }

        // The tokens and groups an Error-severity entry names, found by walking each entry's path, so no token's or group's
        // path is built to compare (the long-name rule, T13.2.4). Warnings never count.
        private HashSet<object> NamedByErrors
        {
            get
            {
                if (Volatile.Read(ref inError) is { } built)
                {
                    return built;
                }

                built = [];
                foreach (var error in Errors)
                {
                    if (error.Severity == TokenErrorSeverity.Error && error.Path is { } path && Find(path) is { } entry)
                    {
                        built.Add((object?)entry.Token ?? entry.Group!);
                    }
                }

                Volatile.Write(ref inError, built);
                return built;
            }
        }

        public static Snapshot Build(TokenDocument[] documents, Snapshot previous, TokenError?[] readFailures)
        {
            var layers = new ResolveLayer[documents.Length];
            var loadErrors = new IReadOnlyList<TokenError>[documents.Length];
            var parsed = new ResolveLayer?[documents.Length];
            var stale = new bool[documents.Length];
            for (var i = 0; i < documents.Length; i++)
            {
                layers[i] = documents[i].ToLayer(out loadErrors[i]);
                parsed[i] = layers[i];
                if (layers[i].Root is null && previous.LastParsedOf(documents[i]) is { } good)
                {
                    // Content that does not read as JSON: keep resolving the layer's last good content in its place.
                    layers[i] = good;
                    parsed[i] = good;
                    stale[i] = true;
                }
                else if (layers[i].Root is null)
                {
                    parsed[i] = null;
                }
            }

            var resolved = TokenResolver.Resolve(layers);
            var staleErrors = new TokenError?[documents.Length];
            var errors = new List<TokenError>();
            for (var i = 0; i < documents.Length; i++)
            {
                // A layer's load errors, then its resolution findings, ordered by position; at one position, load errors first.
                var layerErrors = new List<TokenError>();
                if (readFailures[i] is { } failure)
                {
                    layerErrors.Add(failure.InLayer(documents[i], i));
                }

                foreach (var error in loadErrors[i])
                {
                    var listed = error.InLayer(documents[i], i);
                    layerErrors.Add(listed);
                    if (stale[i])
                    {
                        staleErrors[i] ??= listed;
                    }
                }

                // A layer resolved from its last good content reports its current content's error alone: findings in the old
                // text would count lines and columns in text the document no longer holds.
                if (!stale[i])
                {
                    foreach (var error in resolved.LayerErrors[i])
                    {
                        layerErrors.Add(error.InLayer(documents[i], i));
                    }
                }

                errors.AddRange(StableByPosition(layerErrors));
            }

            CarryLastGood(previous.resolved.Root, resolved.Root);
            return new Snapshot(documents, readFailures, parsed, staleErrors, resolved, errors.AsReadOnly(), previous.Handles, previous.handleErrors, previous.Generation + 1);
        }

        // Object model section 6: a token broken now keeps the value it had in the previous state, its own or the one it was
        // already carrying. The two merged views are walked together by name, so no path is built.
        private static void CarryLastGood(EffectiveGroup? before, EffectiveGroup? after)
        {
            if (before is null || after is null)
            {
                return;
            }

            var open = new List<(EffectiveGroup Before, EffectiveGroup After)> { (before, after) };
            while (open.Count > 0)
            {
                var (old, now) = open[open.Count - 1];
                open.RemoveAt(open.Count - 1);
                foreach (var entry in now.Children)
                {
                    if (old.Find(entry.Name) is not { } was)
                    {
                        continue;
                    }

                    if (entry.Token is { } token && (token.IsBroken || token.KeptRaw) && was.Token is { } previous)
                    {
                        token.LastGood = LastGood(previous);
                    }
                    else if (entry.Group is { } group && was.Group is { } earlier)
                    {
                        open.Add((earlier, group));
                    }
                }
            }
        }

        // T14.3.2: this state as patched from another, and the token it replaced and its replacement.
        private Snapshot? patchedFrom;
        private ResolvedToken? replaced;
        private ResolvedToken? replacement;

        // Tokens something depends on (an alias or pointer names them, a composite's sub-value refers to them) and written
        // tokens with copies inherited through $extends: never patched. Built once per resolution, shared by its patches.
        private Pins? pins;

        public (ResolvedToken Before, ResolvedToken After)? PatchedFrom(Snapshot previous) =>
            ReferenceEquals(patchedFrom, previous) && replaced is not null ? (replaced, replacement!) : null;

        // A number set over a number on a token of this layer, applied by patching this state (T14.3.2), or null when the edit
        // must resolve every layer: the token must be a literal number written in this layer and winning the merge, nothing
        // may depend on it, the layer must be read from its current content, and no resolution finding of the layer may sit
        // after the value on its line (a number edit adds no line break, so only those would move). The patched state shares
        // everything else with this one, which stays unchanged.
        public Snapshot? TryPatch(int layer, TokenDocument document, string path)
        {
            if (staleErrors[layer] is not null || lastParsed[layer] is null)
            {
                return null;
            }

            var entry = Find(path);
            if (entry?.Token is not { } token
                || token.Layer != layer || token.IsInherited || token.IsBroken || token.KeptRaw || token.IsWholeReference
                || token.Target is not null || token.References.Count != 0 || token.Kind != TokenValueKind.Number
                || !string.Equals(token.Type, "number", StringComparison.Ordinal) || token.Node.Kind != NodeKind.Token)
            {
                return null;
            }

            var pinned = pins ??= Pins.Of(this);
            if (pinned.Holds(token) || token.Node.ValueMember is not { } written)
            {
                return null;
            }

            // The node's own source, not the layer's latest: after a patch the other tokens keep the nodes the resolution
            // read, whose spans and whose findings' positions are in that source's coordinates.
            var (line, column) = DocumentReader.PositionOf(token.Node.Source, written.ValueSpan.Start);
            foreach (var finding in resolved.LayerErrors[layer])
            {
                if (finding.Line == line && finding.Column > column)
                {
                    return null;
                }
            }

            var current = document.ToLayer(out var loadErrors);
            if (current.Root is null || TokenDocument.FindNode(current.Root, path) is not { } node
                || node.ValueMember is not { ValueKind: RawValueKind.Number } value
                || !Internal.Numbers.JsonNumber.TryParseDouble(node.Bytes(value.ValueSpan), out var number))
            {
                return null;
            }

            var copy = token.WithNumber(number, node.Raw(value.ValueSpan, RawValueKind.Number, token.Type));
            if (CopyPath(path, entry, copy) is not { } root)
            {
                return null;
            }

            var tokens = new List<ResolvedToken>(resolved.Tokens);
            var index = tokens.IndexOf(token);
            if (index >= 0)
            {
                tokens[index] = copy;
            }

            var parsed = (ResolveLayer?[])lastParsed.Clone();
            parsed[layer] = current;
            var patched = new Snapshot(
                Documents, ReadFailures, parsed, staleErrors, new ResolvedTokens(root, tokens, resolved.LayerErrors),
                LayerErrorsReplaced(layer, document, loadErrors), Handles, handleErrors, Generation + 1)
            {
                patchedFrom = this,
                replaced = token,
                replacement = copy,
                pins = pinned,
            };
            return patched;
        }

        // The merged view with the token at the path replaced: each group from the root down to it copied, the rest shared.
        private EffectiveGroup? CopyPath(string path, EffectiveEntry entry, ResolvedToken copy)
        {
            var groups = new List<(EffectiveGroup Group, string Name)>();
            var group = resolved.Root;
            var start = 0;
            while (group is not null)
            {
                var end = path.IndexOf('.', start);
                var name = end < 0 ? path.Substring(start) : path.Substring(start, end - start);
                groups.Add((group, name));
                if (end < 0)
                {
                    break;
                }

                group = group.Find(name)?.Group;
                start = end + 1;
            }

            if (group is null)
            {
                return null;
            }

            var replacement = new EffectiveEntry(entry.Name, entry.TokenNode, entry.TokenLayer, null) { Token = copy };
            for (var i = groups.Count - 1; i >= 0; i--)
            {
                var (holder, name) = groups[i];
                var copied = holder.With(name, replacement);
                replacement = new EffectiveEntry(holder.Name, null, 0, copied);
            }

            return replacement.Group;
        }

        // This state's errors with one layer's listed again, as Build lists them: its load errors taken from its document's
        // current version (an edit moved their columns), then its resolution findings, which TryPatch made sure did not move.
        private IReadOnlyList<TokenError> LayerErrorsReplaced(int layer, TokenDocument document, IReadOnlyList<TokenError> loadErrors)
        {
            var layerErrors = new List<TokenError>();
            if (ReadFailures[layer] is { } failure)
            {
                layerErrors.Add(failure.InLayer(document, layer));
            }

            foreach (var error in loadErrors)
            {
                layerErrors.Add(error.InLayer(document, layer));
            }

            foreach (var error in resolved.LayerErrors[layer])
            {
                layerErrors.Add(error.InLayer(document, layer));
            }

            var errors = new List<TokenError>(baseErrors.Count);
            var placed = false;
            foreach (var error in baseErrors)
            {
                if (error.LayerIndex == layer)
                {
                    continue;
                }

                if (!placed && error.LayerIndex > layer)
                {
                    errors.AddRange(StableByPosition(layerErrors));
                    placed = true;
                }

                errors.Add(error);
            }

            if (!placed)
            {
                errors.AddRange(StableByPosition(layerErrors));
            }

            return errors.AsReadOnly();
        }

        /// <summary>The tokens of one resolution that something depends on, so a patch would change more than one token.</summary>
        private sealed class Pins
        {
            private readonly HashSet<ResolvedToken> referenced = [];
            private readonly HashSet<ObjectNode> inherited = [];

            public static Pins Of(Snapshot snapshot)
            {
                var pins = new Pins();
                foreach (var token in snapshot.resolved.Tokens)
                {
                    if (token.Target is { } target)
                    {
                        pins.referenced.Add(target);
                    }

                    if (token.ValueToken is { } holder && !ReferenceEquals(holder, token))
                    {
                        pins.referenced.Add(holder);
                    }

                    foreach (var reference in token.References)
                    {
                        if (snapshot.Find(reference.Target.Text)?.Token is { } named)
                        {
                            pins.referenced.Add(named);
                        }
                    }

                    if (token.IsInherited)
                    {
                        pins.inherited.Add(token.Node);
                    }
                }

                return pins;
            }

            public bool Holds(ResolvedToken token) => referenced.Contains(token) || inherited.Contains(token.Node);
        }

        // The same state with another handle-state table: a new handle joined it, or a rebuild refreshed every handle.
        public Snapshot WithHandles(HandleTable handles, TokenError[]? errors = null) =>
            new(Documents, ReadFailures, lastParsed, staleErrors, resolved, baseErrors, handles, errors ?? handleErrors, Generation)
            {
                patchedFrom = patchedFrom,
                replaced = replaced,
                replacement = replacement,
                pins = pins,
            };

        // The last content of a document that read as JSON, if it is a layer here.
        private ResolveLayer? LastParsedOf(TokenDocument document)
        {
            var index = Array.IndexOf(Documents, document);
            return index >= 0 ? lastParsed[index] : null;
        }

        // The error a token reports while its layer is resolved from its last good content; null when the layer is current.
        public TokenError? StaleError(int layer) => layer < staleErrors.Length ? staleErrors[layer] : null;

        private static IReadOnlyList<TokenError> Combine(IReadOnlyList<TokenError> first, TokenError[] then)
        {
            var all = new List<TokenError>(first.Count + then.Length);
            all.AddRange(first);
            all.AddRange(then);
            return all.AsReadOnly();
        }

        // The error-severity entry at a path, the one a token in error reports.
        public TokenError? ErrorAt(string path)
        {
            foreach (var error in baseErrors)
            {
                if (error.Severity == TokenErrorSeverity.Error && string.Equals(error.Path, path, StringComparison.Ordinal))
                {
                    return error;
                }
            }

            return null;
        }

        // The value a token carries forward from this state: its own; while it is broken, the one it already carries; while a
        // Violation leaves it raw, its raw value with the typed value it already carries (QA S2).
        private static GoodValue? LastGood(ResolvedToken previous)
        {
            if (previous.IsBroken)
            {
                return previous.LastGood;
            }

            if (previous.KeptRaw && previous.LastGood is { } kept)
            {
                return new GoodValue(kept.Kind, kept.Number, kept.Typed, previous.Value!.Value);
            }

            return new GoodValue(previous.Kind, previous.Number, previous.Typed, previous.Value!.Value);
        }

        // What a dot path names, found name by name over slices of the path: nothing is allocated, and a long group name is
        // never copied into a key. An empty name finds nothing (spec 5.1.1).
        public EffectiveEntry? Find(string path)
        {
            var group = resolved.Root;
            var start = 0;
            while (group is not null)
            {
                var end = path.IndexOf('.', start);
                var name = end < 0 ? path.AsSpan(start) : path.AsSpan(start, end - start);
                if (name.Length == 0 || group.Find(name) is not { } entry)
                {
                    return null;
                }

                if (end < 0)
                {
                    return entry;
                }

                group = entry.Group;
                start = end + 1;
            }

            return null;
        }

        public ResolvedToken Token(string path)
        {
            ArgumentNullException.ThrowIfNull(path);
            var entry = Find(path);
            if (entry?.Token is { } token)
            {
                return token;
            }

            if (entry?.Group is { } group)
            {
                var root = group.Find("$root")?.Token is not null
                    ? $" Its root token is '{Excerpt.Of(path)}.$root' (spec 6.2)."
                    : string.Empty;
                throw new KeyNotFoundException($"'{Excerpt.Of(path)}' is a group, not a token.{root}");
            }

            throw new KeyNotFoundException($"No token has the path '{Excerpt.Of(path)}'.");
        }

        // A token in error: the exception names the error reported at its path, which says why it has no value.
        public InvalidOperationException InError(string path, ResolvedToken token)
        {
            foreach (var error in Errors)
            {
                if (error.Severity == TokenErrorSeverity.Error && string.Equals(error.Path, path, StringComparison.Ordinal))
                {
                    return new InvalidOperationException($"The token '{Excerpt.Of(path)}' has no value: {TokenErrorNames.Of(error.Kind)}: {error.Message}");
                }
            }

            return new InvalidOperationException(token.Type is null
                ? $"The token '{Excerpt.Of(path)}' has no value: its type cannot be determined."
                : $"The token '{Excerpt.Of(path)}' has no value: it is in error.");
        }

        // A token of a typed type with no typed value: in error, or kept raw with the finding that says why (a Violation).
        public InvalidOperationException NotTyped(string path, ResolvedToken token, string type)
        {
            if (token.IsBroken)
            {
                return InError(path, token);
            }

            // The finding that left the value raw: at the token, or for an alias at the end of its chain, of a kind that can
            // leave a typed type raw, preferring the layer that defines that token.
            var source = token.IsWholeReference && token.ValueToken is { } end ? end : token;
            var sourcePath = source.Path;
            TokenError? found = null;
            foreach (var error in Errors)
            {
                if (error.Kind is TokenErrorKind.UnknownUnit or TokenErrorKind.UnknownColorSpace or TokenErrorKind.TypeMismatch
                    && string.Equals(error.Path, sourcePath, StringComparison.Ordinal))
                {
                    found ??= error;
                    if (error.LayerIndex == source.Layer)
                    {
                        found = error;
                        break;
                    }
                }
            }

            var at = ReferenceEquals(source, token) ? string.Empty : $" at '{Excerpt.Of(sourcePath)}'";
            return new InvalidOperationException(found is null
                ? $"The token '{Excerpt.Of(path)}' has no {type} value; it is kept raw."
                : $"The token '{Excerpt.Of(path)}' has no {type} value; it is kept raw: {TokenErrorNames.Of(found.Kind)}{at}: {found.Message}");
        }

        // What the listing shows for one token or group. No path is built here; the entry builds its own when read.
        public TokenInfo Describe(EffectiveEntry entry)
        {
            if (entry.Group is { } group)
            {
                var (deprecated, reason) = Deprecation(null, group);
                return new TokenInfo(
                    group, group.Type?.Member.Text, group.Description?.Member.Text, deprecated, reason,
                    Raw(group.Extensions), group.Layer, isInherited: group.Local is null, NamedByErrors.Contains(group));
            }

            var token = entry.Token!;
            var node = token.Node;
            var (tokenDeprecated, tokenReason) = Deprecation(node.DeprecatedMember, token.Group);
            return new TokenInfo(
                token, token.Type, token.Kind, node.Description, tokenDeprecated, tokenReason,
                node.Extensions, token.Layer, token.IsInherited, NamedByErrors.Contains(token) || StaleError(token.Layer) is not null);
        }

        private static List<TokenError> StableByPosition(List<TokenError> errors)
        {
            var order = new int[errors.Count];
            for (var i = 0; i < order.Length; i++)
            {
                order[i] = i;
            }

            Array.Sort(order, (a, b) =>
            {
                var x = errors[a];
                var y = errors[b];
                var compared = x.Line.CompareTo(y.Line);
                compared = compared != 0 ? compared : x.Column.CompareTo(y.Column);
                return compared != 0 ? compared : a.CompareTo(b);
            });

            var sorted = new List<TokenError>(order.Length);
            foreach (var i in order)
            {
                sorted.Add(errors[i]);
            }

            return sorted;
        }

        // Every group and token of the merged view, each group before what it holds (the order resolution collected the
        // tokens in).
        private IReadOnlyList<TokenInfo> BuildListing()
        {
            var list = new List<TokenInfo>();
            if (resolved.Root is not { } root)
            {
                return list.AsReadOnly();
            }

            var open = new List<(EffectiveGroup Group, int Next)> { (root, 0) };
            while (open.Count > 0)
            {
                var (group, next) = open[open.Count - 1];
                if (next == group.Children.Count)
                {
                    open.RemoveAt(open.Count - 1);
                    continue;
                }

                open[open.Count - 1] = (group, next + 1);
                var entry = group.Children[next];
                if (entry.Group is not null || entry.Token is not null)
                {
                    list.Add(Describe(entry));
                }

                if (entry.Group is { } child)
                {
                    open.Add((child, 0));
                }
            }

            return list.AsReadOnly();
        }

        private static RawTokenValue? Raw(LayerMember? member) => member is { } written ? written.Node.Raw(written.Member) : null;

        // Spec 5.2.4, 6.3.1: the nearest valid $deprecated, the token's own first, then each group up the merged view, so a
        // group's flag reaches what it holds and a child's own false overrides it.
        private static (bool Deprecated, string? Reason) Deprecation(Member? own, EffectiveGroup? group)
        {
            if (Decide(own) is { } decided)
            {
                return decided;
            }

            for (; group is not null; group = group.Parent)
            {
                if (Decide(group.Deprecated?.Member) is { } inherited)
                {
                    return inherited;
                }
            }

            return (false, null);
        }

        private static (bool, string?)? Decide(Member? member) => member?.ValueKind switch
        {
            RawValueKind.True => (true, null),
            RawValueKind.False => (false, null),
            RawValueKind.String => (true, member.Text),
            _ => null,
        };
    }
}
