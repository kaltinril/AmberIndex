using System;
using System.Threading;
using AmberIndex.Internal;
using AmberIndex.Reading;
using AmberIndex.Resolving;
using AmberIndex.Writing;

namespace AmberIndex;

public sealed partial class TokenSet
{
    // A test seam (T03.7.3): a refusal injected for one layer after its edit is computed, to show no layer changes.
    internal Func<int, TokenError?>? LayerCheckForTests { get; set; }

    /// <summary>
    /// Renames a token or group in every layer that writes it, and rewrites every reference to it or to anything in it in
    /// every layer: curly-brace aliases, <c>$ref</c> JSON Pointers and <c>$extends</c>.
    /// </summary>
    /// <param name="path">The dot path of the token or group, such as <c>Enemy.Speed</c>. Case-sensitive.</param>
    /// <param name="newName">The new name, such as <c>Pace</c>; the item stays in its group.</param>
    /// <returns>
    /// The result: applied, or refused with a <see cref="TokenError"/> and every layer unchanged. Refused when no layer
    /// writes the path, or it is empty or exists only by inheritance (<see cref="TokenErrorKind.PathNotFound"/>), when
    /// <paramref name="newName"/> is empty, holds <c>{</c>, <c>}</c> or <c>.</c>, or starts with <c>$</c>
    /// (<see cref="TokenErrorKind.InvalidName"/>, spec 5.1.1), when the path names a group's <c>$root</c> token
    /// (<see cref="TokenErrorKind.InvalidRootToken"/>), when the new path exists in the merged layers or a layer's group
    /// already has a member of that name, or a name on the path is written more than once
    /// (<see cref="TokenErrorKind.DuplicateKey"/>), when a layer could not be read (its load error), and when the rename
    /// would add an error or stop a token that resolves now from resolving (that error's kind).
    /// </returns>
    /// <exception cref="ArgumentNullException"><paramref name="path"/> or <paramref name="newName"/> is <see langword="null"/>.</exception>
    /// <remarks>
    /// <para>
    /// Each changed layer is one new version with only the renamed key and the rewritten reference strings changed. Aliases
    /// inside composite values are rewritten at the positions the type reads as aliases (matrix A18), and in values of a type
    /// the library keeps raw, every wholly braced string; text such as a <c>$deprecated</c> message is never rewritten
    /// (spec 5.2.4). The set reads the renamed layers afterwards. Renaming to the current name changes nothing.
    /// </para>
    /// <para>
    /// Every layer of the set is edited in memory, also one the caller has not asked to save; a layer's
    /// <see cref="TokenDocument.Version"/> says whether it changed.
    /// </para>
    /// </remarks>
    public TokenEditResult Rename(string path, string newName)
    {
        ArgumentNullException.ThrowIfNull(path);
        ArgumentNullException.ThrowIfNull(newName);
        return Relocate(path, newName, newParent: null);
    }

    /// <summary>
    /// Moves a token or group into another group in every layer that writes it, and rewrites every reference to it or to
    /// anything in it in every layer: curly-brace aliases, <c>$ref</c> JSON Pointers and <c>$extends</c>.
    /// </summary>
    /// <param name="path">The dot path of the token or group, such as <c>colors.red</c>. Case-sensitive.</param>
    /// <param name="newParentPath">The dot path of the group it moves into, such as <c>swatches</c>; the empty string for the root group.</param>
    /// <returns>
    /// The result, refused for the reasons of <see cref="Rename(string, string)"/> that apply, and when the new parent is
    /// not a group of the merged layers, or is the item or inside it (<see cref="TokenErrorKind.PathNotFound"/>), or a layer
    /// writes a token where the new parent should be (<see cref="TokenErrorKind.ValueAndChildren"/>).
    /// </returns>
    /// <exception cref="ArgumentNullException"><paramref name="path"/> or <paramref name="newParentPath"/> is <see langword="null"/>.</exception>
    /// <remarks>
    /// In each layer that writes the item, its text leaves its group (with its comma, and its lines when it has them to
    /// itself) and is written at the end of the new group, laid out like its new neighbours and indented for its new depth;
    /// a layer that does not write the new group gets it. Comments stay where they are. Moving into the group the item is in
    /// changes nothing.
    /// </remarks>
    public TokenEditResult Move(string path, string newParentPath)
    {
        ArgumentNullException.ThrowIfNull(path);
        ArgumentNullException.ThrowIfNull(newParentPath);
        return Relocate(path, newName: null, newParentPath);
    }

    private static TokenEditResult Refused(TokenErrorKind kind, string path, string message) =>
        TokenEditResult.Refused(TokenDocument.Unplaced(kind, path, message));

    private static ResolvedTokens ResolveStates(TokenDocument[] documents, TokenDocument.DocumentState[] states)
    {
        var layers = new ResolveLayer[documents.Length];
        for (var i = 0; i < documents.Length; i++)
        {
            layers[i] = new ResolveLayer(states[i].Source, states[i].Root, documents[i].IsStrict, documents[i].MaxAliasChainLength);
        }

        return TokenResolver.Resolve(layers);
    }

    // The edit is evaluated and published inside every layer's edit lock, taken in layer order, so the layers change
    // together or not at all (T03.7.3).
    private TokenEditResult Relocate(string path, string? newName, string? newParent)
    {
        PendingEvents? events = null;
        TokenEditResult result;
        lock (layerLock)
        {
            var documents = snapshot.Documents;
            var taken = 0;
            try
            {
                for (; taken < documents.Length; taken++)
                {
                    Monitor.Enter(documents[taken].EditLock);
                }

                result = RelocateLocked(documents, path, newName, newParent, ref events);
            }
            finally
            {
                for (var i = taken - 1; i >= 0; i--)
                {
                    Monitor.Exit(documents[i].EditLock);
                }
            }
        }

        // One commit for every layer the edit changed, its events raised once every lock is released.
        events?.Raise();
        return result;
    }

    private TokenEditResult RelocateLocked(TokenDocument[] documents, string path, string? newName, string? newParent, ref PendingEvents? events)
    {
        var states = new TokenDocument.DocumentState[documents.Length];
        for (var i = 0; i < documents.Length; i++)
        {
            states[i] = documents[i].CurrentState;
            if (states[i].Root is null)
            {
                return TokenEditResult.Refused(states[i].Errors[0]);
            }
        }

        if (!TokenPath.TryParse(path, out var from))
        {
            return Refused(TokenErrorKind.PathNotFound, path, $"No token or group has the path '{Excerpt.Of(path)}'.");
        }

        var name = from.Text.Substring(from.Text.LastIndexOf('.') + 1);
        var parentText = name.Length == from.Text.Length ? string.Empty : from.Text.Substring(0, from.Text.Length - name.Length - 1);
        string toText;
        if (newName is not null)
        {
            if (name == "$root")
            {
                return Refused(TokenErrorKind.InvalidRootToken, path, $"'{Excerpt.Of(path)}' is its group's root token, whose name is $root (spec 6.2).");
            }

            if (!TokenPath.IsValidName(newName.AsSpan(), out _))
            {
                return Refused(TokenErrorKind.InvalidName, path, $"'{Excerpt.Of(newName)}' is not a valid name: names are not empty, hold no brace or period, and do not start with $ (spec 5.1.1).");
            }

            toText = parentText.Length == 0 ? newName : parentText + "." + newName;
        }
        else
        {
            if (newParent!.Length != 0 && !TokenPath.TryParse(newParent, out _))
            {
                return Refused(TokenErrorKind.PathNotFound, path, $"No group has the path '{Excerpt.Of(newParent)}'.");
            }

            if (newParent == from.Text || newParent.StartsWith(from.Text + ".", StringComparison.Ordinal))
            {
                return Refused(TokenErrorKind.PathNotFound, path, $"'{Excerpt.Of(path)}' cannot move into itself.");
            }

            toText = newParent.Length == 0 ? name : newParent + "." + name;
        }

        var before = ResolveStates(documents, states);
        if (TokenResolver.Navigate(before.Root, from) is not { } item)
        {
            return Refused(TokenErrorKind.PathNotFound, path, $"No token or group has the path '{Excerpt.Of(path)}'.");
        }

        if (newParent is { Length: > 0 } && (!TokenPath.TryParse(newParent, out var parentPath) || before.FindGroup(parentPath) is null))
        {
            return Refused(TokenErrorKind.PathNotFound, path, $"'{Excerpt.Of(newParent)}' is not a group, so '{Excerpt.Of(path)}' cannot move into it.");
        }

        if (toText == from.Text)
        {
            return TokenEditResult.Success;
        }

        TokenPath.TryParse(toText, out var to);
        if (TokenResolver.Navigate(before.Root, to) is not null)
        {
            return Refused(TokenErrorKind.DuplicateKey, path, $"'{Excerpt.Of(toText)}' already exists.");
        }

        var written = false;
        foreach (var state in states)
        {
            written |= TokenDocument.FindNode(state.Root, from.Text) is not null;
        }

        if (!written)
        {
            return Refused(TokenErrorKind.PathNotFound, path, $"No layer writes '{Excerpt.Of(path)}'; it exists only by inheritance through $extends, so rename or move it where it is defined.");
        }

        var relocation = new Relocation(from, to, isMove: newParent is not null);
        var edited = new TokenDocument.DocumentState[documents.Length];
        var changed = false;
        for (var i = 0; i < documents.Length; i++)
        {
            edited[i] = states[i];
            if (documents[i].Relocate(states[i], relocation, before, i, out var bytes) is { } refusal)
            {
                return TokenEditResult.Refused(refusal);
            }

            if (bytes is not null)
            {
                var (errors, root) = DocumentReader.Read(bytes, documents[i].IsStrict, documents[i].MaxFileSize);
                if (root is null)
                {
                    return TokenEditResult.Refused(errors[0]);
                }

                if (TokenDocument.FirstNewError(states[i].Errors, errors) is { } added)
                {
                    return Refused(added.Kind, path, $"The edit would add an error to layer {i}: {added.Message}");
                }

                edited[i] = new TokenDocument.DocumentState(bytes, errors, root, states[i].Version + 1);
                changed = true;
            }

            if (LayerCheckForTests?.Invoke(i) is { } injected)
            {
                return TokenEditResult.Refused(injected);
            }
        }

        if (!changed)
        {
            return TokenEditResult.Success;
        }

        if (Check(documents, edited, before, item, relocation, path) is { } broken)
        {
            return TokenEditResult.Refused(broken);
        }

        for (var i = 0; i < documents.Length; i++)
        {
            if (!ReferenceEquals(edited[i], states[i]))
            {
                documents[i].Publish(edited[i]);
            }
        }

        events = Commit(documents, snapshot.ReadFailures);
        return TokenEditResult.Success;
    }

    // The merged layers after the edit must not hold a broken token that resolved before (the item compared at its new
    // path) or an error they did not hold (an error at the item or inside it compared at its new path).
    private static TokenError? Check(TokenDocument[] documents, TokenDocument.DocumentState[] edited, ResolvedTokens before, EffectiveEntry item, Relocation relocation, string path)
    {
        var after = ResolveStates(documents, edited);
        var other = TokenDocument.FirstNewlyBrokenByPath(before, after);
        if (other is null && TokenResolver.Navigate(after.Root, relocation.To) is { } moved)
        {
            other = TokenDocument.FirstNewlyBroken(item, moved);
        }

        if (other is not null)
        {
            var cause = TokenDocument.BreakingError(after, other);
            return TokenDocument.Unplaced(cause.Kind, path, $"The edit to '{Excerpt.Of(path)}' would stop '{Excerpt.Of(other.Path)}' from resolving: {cause.Message}");
        }

        // Accepted by default (2026-11-30): a move never retypes a token, even when everything still resolves.
        var retyped = (after.Root is not null && before.Root is not null ? TokenDocument.FirstRetyped(before.Root, after.Root) : null)
            ?? (TokenResolver.Navigate(after.Root, relocation.To) is { } landed ? TokenDocument.FirstRetyped(item, landed) : null);
        if (retyped is { } pair)
        {
            return TokenDocument.Unplaced(TokenErrorKind.TypeMismatch, path, $"The edit to '{Excerpt.Of(path)}' would change the type of '{Excerpt.Of(pair.After.Path)}' from '{Excerpt.Of(pair.Before.Type)}' to '{Excerpt.Of(pair.After.Type)}'; move it to a group of its type, or give it its own $type first.");
        }

        var from = relocation.From.Text;
        var under = from + ".";
        var to = relocation.To.Text;
        Func<TokenError, bool>? inherited = TokenDocument.HasError(before.Errors, TokenErrorKind.ExtendsTooLarge)
            ? error => error.Path is { } errorPath && !WrittenAnywhere(edited, errorPath)
            : null;
        var broken = TokenDocument.FirstNewError(
            before.Errors,
            after.Errors,
            inherited,
            errorPath => errorPath == from ? to : errorPath.StartsWith(under, StringComparison.Ordinal) ? to + errorPath.Substring(from.Length) : errorPath);
        return broken is null
            ? null
            : TokenDocument.Unplaced(broken.Kind, path, $"The edit would add an error to the resolved tokens: {broken.Message}");
    }

    private static bool WrittenAnywhere(TokenDocument.DocumentState[] states, string path)
    {
        foreach (var state in states)
        {
            if (TokenDocument.FindNode(state.Root, path) is not null)
            {
                return true;
            }
        }

        return false;
    }
}
