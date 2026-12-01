using System;
using System.Collections.Generic;
using AmberIndex.Internal;
using AmberIndex.Resolving;

namespace AmberIndex;

/// <content>
/// Typed handles for the official types Phase 10 resolves (F10.6): one column of handle states per type, refreshed and
/// diffed like the number and raw handles.
/// </content>
public sealed partial class TokenSet
{
    private readonly TypedColumn[] typedColumns =
    [
        new TypedColumn<TokenDimension>(0, TokenValueKind.Dimension),
        new TypedColumn<TokenDuration>(1, TokenValueKind.Duration),
        new TypedColumn<TokenColor>(2, TokenValueKind.Color),
        new TypedColumn<TokenFontWeight>(3, TokenValueKind.FontWeight),
        new TypedColumn<TokenFontFamily>(4, TokenValueKind.FontFamily),
        new TypedColumn<TokenCubicBezier>(5, TokenValueKind.CubicBezier),
        new TypedColumn<TokenStrokeStyle>(6, TokenValueKind.StrokeStyle),
        new TypedColumn<TokenBorder>(7, TokenValueKind.Border),
        new TypedColumn<TokenTransition>(8, TokenValueKind.Transition),
        new TypedColumn<TokenShadow>(9, TokenValueKind.Shadow),
        new TypedColumn<TokenGradient>(10, TokenValueKind.Gradient),
        new TypedColumn<TokenTypography>(11, TokenValueKind.Typography),
    ];

    /// <summary>Returns the set's handle reading a <c>dimension</c> token, created on first use.</summary>
    /// <param name="path">The dot path, such as <c>spacing.small</c>.</param>
    /// <returns>The handle; the same one for every call with this path.</returns>
    /// <exception cref="ArgumentNullException"><paramref name="path"/> is <see langword="null"/>.</exception>
    /// <exception cref="KeyNotFoundException">No token has the path; a group's path included. A typo fails here, at startup.</exception>
    /// <exception cref="InvalidOperationException">The token is not a <c>dimension</c>, its value is kept raw, or it is in error and never had a good value.</exception>
    /// <remarks>A token in error that had a good value gets a handle reading that value, with <c>State.IsInError</c> set.</remarks>
    public TypedTokenHandle<TokenDimension> Dimension(string path) => TypedHandle<TokenDimension>(path, 0);

    /// <inheritdoc cref="Dimension(string)"/>
    public TypedTokenHandle<TokenDimension> Dimension(TokenPath path) => Dimension(path.Text);

    /// <summary>Returns the set's handle reading a <c>duration</c> token, created on first use.</summary>
    /// <param name="path">The dot path, such as <c>motion.fast</c>.</param>
    /// <returns>The handle; the same one for every call with this path.</returns>
    /// <exception cref="ArgumentNullException"><paramref name="path"/> is <see langword="null"/>.</exception>
    /// <exception cref="KeyNotFoundException">No token has the path; a group's path included. A typo fails here, at startup.</exception>
    /// <exception cref="InvalidOperationException">The token is not a <c>duration</c>, its value is kept raw, or it is in error and never had a good value.</exception>
    /// <remarks>A token in error that had a good value gets a handle reading that value, with <c>State.IsInError</c> set.</remarks>
    public TypedTokenHandle<TokenDuration> Duration(string path) => TypedHandle<TokenDuration>(path, 1);

    /// <inheritdoc cref="Duration(string)"/>
    public TypedTokenHandle<TokenDuration> Duration(TokenPath path) => Duration(path.Text);

    /// <summary>Returns the set's handle reading a <c>color</c> token, created on first use.</summary>
    /// <param name="path">The dot path, such as <c>brand.primary</c>.</param>
    /// <returns>The handle; the same one for every call with this path.</returns>
    /// <exception cref="ArgumentNullException"><paramref name="path"/> is <see langword="null"/>.</exception>
    /// <exception cref="KeyNotFoundException">No token has the path; a group's path included. A typo fails here, at startup.</exception>
    /// <exception cref="InvalidOperationException">The token is not a <c>color</c>, its value is kept raw, or it is in error and never had a good value.</exception>
    /// <remarks>A token in error that had a good value gets a handle reading that value, with <c>State.IsInError</c> set.</remarks>
    public TypedTokenHandle<TokenColor> Color(string path) => TypedHandle<TokenColor>(path, 2);

    /// <inheritdoc cref="Color(string)"/>
    public TypedTokenHandle<TokenColor> Color(TokenPath path) => Color(path.Text);

    /// <summary>Returns the set's handle reading a <c>fontWeight</c> token, created on first use.</summary>
    /// <param name="path">The dot path, such as <c>typography.bold</c>.</param>
    /// <returns>The handle; the same one for every call with this path.</returns>
    /// <exception cref="ArgumentNullException"><paramref name="path"/> is <see langword="null"/>.</exception>
    /// <exception cref="KeyNotFoundException">No token has the path; a group's path included. A typo fails here, at startup.</exception>
    /// <exception cref="InvalidOperationException">The token is not a <c>fontWeight</c>, or it is in error and never had a good value.</exception>
    /// <remarks>A token in error that had a good value gets a handle reading that value, with <c>State.IsInError</c> set.</remarks>
    public TypedTokenHandle<TokenFontWeight> FontWeight(string path) => TypedHandle<TokenFontWeight>(path, 3);

    /// <inheritdoc cref="FontWeight(string)"/>
    public TypedTokenHandle<TokenFontWeight> FontWeight(TokenPath path) => FontWeight(path.Text);

    /// <summary>Returns the set's handle reading a <c>fontFamily</c> token, created on first use.</summary>
    /// <param name="path">The dot path, such as <c>typography.body</c>.</param>
    /// <returns>The handle; the same one for every call with this path.</returns>
    /// <exception cref="ArgumentNullException"><paramref name="path"/> is <see langword="null"/>.</exception>
    /// <exception cref="KeyNotFoundException">No token has the path; a group's path included. A typo fails here, at startup.</exception>
    /// <exception cref="InvalidOperationException">The token is not a <c>fontFamily</c>, or it is in error and never had a good value.</exception>
    /// <remarks>A token in error that had a good value gets a handle reading that value, with <c>State.IsInError</c> set.</remarks>
    public TypedTokenHandle<TokenFontFamily> FontFamily(string path) => TypedHandle<TokenFontFamily>(path, 4);

    /// <inheritdoc cref="FontFamily(string)"/>
    public TypedTokenHandle<TokenFontFamily> FontFamily(TokenPath path) => FontFamily(path.Text);

    /// <summary>Returns the set's handle reading a <c>cubicBezier</c> token, created on first use.</summary>
    /// <param name="path">The dot path, such as <c>motion.standard</c>.</param>
    /// <returns>The handle; the same one for every call with this path.</returns>
    /// <exception cref="ArgumentNullException"><paramref name="path"/> is <see langword="null"/>.</exception>
    /// <exception cref="KeyNotFoundException">No token has the path; a group's path included. A typo fails here, at startup.</exception>
    /// <exception cref="InvalidOperationException">The token is not a <c>cubicBezier</c>, or it is in error and never had a good value.</exception>
    /// <remarks>A token in error that had a good value gets a handle reading that value, with <c>State.IsInError</c> set.</remarks>
    public TypedTokenHandle<TokenCubicBezier> CubicBezier(string path) => TypedHandle<TokenCubicBezier>(path, 5);

    /// <inheritdoc cref="CubicBezier(string)"/>
    public TypedTokenHandle<TokenCubicBezier> CubicBezier(TokenPath path) => CubicBezier(path.Text);

    /// <summary>Returns the set's handle reading a <c>strokeStyle</c> token, created on first use.</summary>
    /// <param name="path">The dot path, such as <c>border.style</c>.</param>
    /// <returns>The handle; the same one for every call with this path.</returns>
    /// <exception cref="ArgumentNullException"><paramref name="path"/> is <see langword="null"/>.</exception>
    /// <exception cref="KeyNotFoundException">No token has the path; a group's path included. A typo fails here, at startup.</exception>
    /// <exception cref="InvalidOperationException">The token is not a <c>strokeStyle</c>, its value is kept raw, or it is in error and never had a good value.</exception>
    /// <remarks>A token in error that had a good value gets a handle reading that value, with <c>State.IsInError</c> set.</remarks>
    public TypedTokenHandle<TokenStrokeStyle> StrokeStyle(string path) => TypedHandle<TokenStrokeStyle>(path, 6);

    /// <inheritdoc cref="StrokeStyle(string)"/>
    public TypedTokenHandle<TokenStrokeStyle> StrokeStyle(TokenPath path) => StrokeStyle(path.Text);

    /// <summary>Returns the set's handle reading a <c>border</c> token, created on first use.</summary>
    /// <param name="path">The dot path, such as <c>card.outline</c>.</param>
    /// <returns>The handle; the same one for every call with this path.</returns>
    /// <exception cref="ArgumentNullException"><paramref name="path"/> is <see langword="null"/>.</exception>
    /// <exception cref="KeyNotFoundException">No token has the path; a group's path included. A typo fails here, at startup.</exception>
    /// <exception cref="InvalidOperationException">The token is not a <c>border</c>, its value is kept raw, or it is in error and never had a good value.</exception>
    /// <remarks>A token in error that had a good value gets a handle reading that value, with <c>State.IsInError</c> set.</remarks>
    public TypedTokenHandle<TokenBorder> Border(string path) => TypedHandle<TokenBorder>(path, 7);

    /// <inheritdoc cref="Border(string)"/>
    public TypedTokenHandle<TokenBorder> Border(TokenPath path) => Border(path.Text);

    /// <summary>Returns the set's handle reading a <c>transition</c> token, created on first use.</summary>
    /// <param name="path">The dot path, such as <c>motion.enter</c>.</param>
    /// <returns>The handle; the same one for every call with this path.</returns>
    /// <exception cref="ArgumentNullException"><paramref name="path"/> is <see langword="null"/>.</exception>
    /// <exception cref="KeyNotFoundException">No token has the path; a group's path included. A typo fails here, at startup.</exception>
    /// <exception cref="InvalidOperationException">The token is not a <c>transition</c>, its value is kept raw, or it is in error and never had a good value.</exception>
    /// <remarks>A token in error that had a good value gets a handle reading that value, with <c>State.IsInError</c> set.</remarks>
    public TypedTokenHandle<TokenTransition> Transition(string path) => TypedHandle<TokenTransition>(path, 8);

    /// <inheritdoc cref="Transition(string)"/>
    public TypedTokenHandle<TokenTransition> Transition(TokenPath path) => Transition(path.Text);

    /// <summary>Returns the set's handle reading a <c>shadow</c> token, created on first use.</summary>
    /// <param name="path">The dot path, such as <c>elevation.raised</c>.</param>
    /// <returns>The handle; the same one for every call with this path.</returns>
    /// <exception cref="ArgumentNullException"><paramref name="path"/> is <see langword="null"/>.</exception>
    /// <exception cref="KeyNotFoundException">No token has the path; a group's path included. A typo fails here, at startup.</exception>
    /// <exception cref="InvalidOperationException">The token is not a <c>shadow</c>, its value is kept raw, or it is in error and never had a good value.</exception>
    /// <remarks>A token in error that had a good value gets a handle reading that value, with <c>State.IsInError</c> set.</remarks>
    public TypedTokenHandle<TokenShadow> Shadow(string path) => TypedHandle<TokenShadow>(path, 9);

    /// <inheritdoc cref="Shadow(string)"/>
    public TypedTokenHandle<TokenShadow> Shadow(TokenPath path) => Shadow(path.Text);

    /// <summary>Returns the set's handle reading a <c>gradient</c> token, created on first use.</summary>
    /// <param name="path">The dot path, such as <c>brand.fade</c>.</param>
    /// <returns>The handle; the same one for every call with this path.</returns>
    /// <exception cref="ArgumentNullException"><paramref name="path"/> is <see langword="null"/>.</exception>
    /// <exception cref="KeyNotFoundException">No token has the path; a group's path included. A typo fails here, at startup.</exception>
    /// <exception cref="InvalidOperationException">The token is not a <c>gradient</c>, its value is kept raw, or it is in error and never had a good value.</exception>
    /// <remarks>A token in error that had a good value gets a handle reading that value, with <c>State.IsInError</c> set.</remarks>
    public TypedTokenHandle<TokenGradient> Gradient(string path) => TypedHandle<TokenGradient>(path, 10);

    /// <inheritdoc cref="Gradient(string)"/>
    public TypedTokenHandle<TokenGradient> Gradient(TokenPath path) => Gradient(path.Text);

    /// <summary>Returns the set's handle reading a <c>typography</c> token, created on first use.</summary>
    /// <param name="path">The dot path, such as <c>text.body</c>.</param>
    /// <returns>The handle; the same one for every call with this path.</returns>
    /// <exception cref="ArgumentNullException"><paramref name="path"/> is <see langword="null"/>.</exception>
    /// <exception cref="KeyNotFoundException">No token has the path; a group's path included. A typo fails here, at startup.</exception>
    /// <exception cref="InvalidOperationException">The token is not a <c>typography</c>, its value is kept raw, or it is in error and never had a good value.</exception>
    /// <remarks>A token in error that had a good value gets a handle reading that value, with <c>State.IsInError</c> set.</remarks>
    public TypedTokenHandle<TokenTypography> Typography(string path) => TypedHandle<TokenTypography>(path, 11);

    /// <inheritdoc cref="Typography(string)"/>
    public TypedTokenHandle<TokenTypography> Typography(TokenPath path) => Typography(path.Text);

    private TypedTokenHandle<T> TypedHandle<T>(string path, int index)
        where T : struct, IEquatable<T>
    {
        ArgumentNullException.ThrowIfNull(path);
        lock (layerLock)
        {
            var column = (TypedColumn<T>)typedColumns[index];
            var value = Typed<T>(path, column.Kind);
            if (column.Handles.Find(path) is { } known)
            {
                return known;
            }

            var handle = column.Handles.Add(path, new TypedTokenHandle<T>(this, path, column.Handles.Count, index));
            var current = snapshot;
            var typed = (Array?[])current.Handles.Typed.Clone();
            typed[index] = Append((TokenHandleState<T>[]?)typed[index] ?? [], State(current, path, value));
            snapshot = current.WithHandles(current.Handles.With(typed: typed));
            return handle;
        }
    }

    // Every typed column's states in a newly built snapshot; a column with no handle stays empty.
    private Array?[] RefreshTyped(Snapshot built, HandleTable previous, List<TokenError> errors)
    {
        var typed = new Array?[typedColumns.Length];
        for (var i = 0; i < typed.Length; i++)
        {
            typed[i] = typedColumns[i].Refresh(built, previous.Typed[i], errors);
        }

        return typed;
    }

    // The typed handles as they are now, for raising events outside the writer lock.
    private Array?[] TypedSnapshot()
    {
        var handles = new Array?[typedColumns.Length];
        for (var i = 0; i < handles.Length; i++)
        {
            handles[i] = typedColumns[i].Snapshot();
        }

        return handles;
    }

    private void RaiseTyped(Array?[] handles, HandleTable before, HandleTable after)
    {
        for (var i = 0; i < typedColumns.Length; i++)
        {
            typedColumns[i].Raise(handles[i], before.Typed[i], after.Typed[i]);
        }
    }

    /// <summary>One typed handle column, through which the set treats every typed column alike.</summary>
    private abstract class TypedColumn
    {
        protected TypedColumn(int index, TokenValueKind kind)
        {
            Index = index;
            Kind = kind;
        }

        public int Index { get; }

        public TokenValueKind Kind { get; }

        public abstract Array? Refresh(Snapshot built, Array? previous, List<TokenError> errors);

        public abstract Array? Snapshot();

        public abstract void Raise(Array? handles, Array? before, Array? after);
    }

    private sealed class TypedColumn<T> : TypedColumn
        where T : struct, IEquatable<T>
    {
        public TypedColumn(int index, TokenValueKind kind)
            : base(index, kind)
        {
        }

        public HandleColumn<TypedTokenHandle<T>> Handles { get; } = new();

        // The value each handle reads in the new state, or its last good value with an error saying why it cannot read one.
        public override Array? Refresh(Snapshot built, Array? previous, List<TokenError> errors)
        {
            if (Handles.Count == 0)
            {
                return null;
            }

            var before = (TokenHandleState<T>[])previous!;
            var type = TypeName(Kind);
            var states = new TokenHandleState<T>[Handles.Count];
            for (var i = 0; i < states.Length; i++)
            {
                var path = Handles[i].Path;
                var token = built.Find(path)?.Token;
                if (token is not null && TryValue(token, out var kind, out _, out var typed, out _) && kind == Kind)
                {
                    states[i] = State(built, path, (T)typed!, token.IsBroken);
                    continue;
                }

                var error = token is null
                    ? Listed(errors, TokenErrorKind.PathNotFound, path, $"No token has the path '{Excerpt.Of(path)}' any more; its handle keeps its last good value until the path returns.")
                    : token.Good() is null ? built.ErrorAt(path) ?? before[i].Error
                    : string.Equals(token.Type, type, StringComparison.Ordinal)
                        ? Listed(errors, TokenErrorKind.TypeMismatch, path, $"The token '{Excerpt.Of(path)}' has no {type} value now: a warning leaves it raw; its handle keeps its last good value.")
                        : Listed(errors, TokenErrorKind.TypeMismatch, path, $"The token '{Excerpt.Of(path)}' is now of type '{Excerpt.Of(token.Type)}', which its {type} handle cannot read; the handle keeps its last good value.");
                states[i] = new TokenHandleState<T>(before[i].Value, error, built.Generation);
            }

            return states;
        }

        public override Array? Snapshot() => Handles.Count == 0 ? null : Handles.Snapshot();

        // Changed fires on each handle whose typed value differs, by the value type's own equality (its written form).
        public override void Raise(Array? handles, Array? before, Array? after)
        {
            if (handles is not TypedTokenHandle<T>[] live || before is not TokenHandleState<T>[] old || after is not TokenHandleState<T>[] now)
            {
                return;
            }

            for (var i = 0; i < old.Length && i < live.Length && i < now.Length; i++)
            {
                if (!old[i].Value.Equals(now[i].Value))
                {
                    live[i].OnChanged(old[i].Value, now[i].Value);
                }
            }
        }
    }
}
