# Layers and overrides

A `TokenSet` is an ordered stack of documents. Each document added with `AddLayer` goes on top and overrides the layers below it, by path. The layers merge the way the [DTCG Resolver Module 2025.10](https://www.designtokens.org/TR/2025.10/resolver/) merges sources:

- The layer added last wins for each path, and it replaces a token whole (its `$value`, `$type`, `$description` and the rest).
- Group properties such as `$type` and `$description` are merged one by one, the later layer winning for each.
- A later layer may add paths no earlier layer has.
- Aliases, `$ref` pointers and `$extends` resolve after the merge, so they may point across layers.

## A base file and an override

The base file from [Getting started](getting-started.md):

[!code-json[](examples/game.tokens.json)]

An override file for a harder difficulty. It writes no `$type`: its tokens take `number` from the merged `Enemy` group.

[!code-json[](examples/hard.tokens.json)]

Stack them, base first:

[!code-csharp[](../../tests/AmberIndex.Tests/Docs/LayersSnippets.cs#layers)]

`Enemy.Boss.Speed` aliases `{Enemy.Speed}`, and the alias resolves after the merge, so the boss follows the hard-mode speed without the override file mentioning the boss.

## Which layer a value comes from

`TryGetInfo` (and each entry of `GetTokens`) names the layer that writes a token last:

[!code-csharp[](../../tests/AmberIndex.Tests/Docs/LayersSnippets.cs#which-layer)]

## Problems across layers

`TokenSet.Errors` lists every layer's problems, in layer order. Each `TokenError` names its `LayerIndex` and its `Document`, and its line and column count in that document. A layer that relies on another (an alias to a token only the base defines, a `$type` only the base's group sets) is not an error, because resolution sees the merged layers. See [Errors and Strict](errors-and-strict.md).

## Documents and sets

A document belongs to at most one set at a time; adding it to a second set throws `InvalidOperationException`. A copy can join another set:

[!code-csharp[](../../tests/AmberIndex.Tests/Docs/LayersSnippets.cs#one-set)]

An edit to a document in a set updates the set at once: queries and handles read the new value, and the set raises its `Changed` event (and `ErrorsChanged` when the problems change), as a reload of the edited file would:

[!code-csharp[](../../tests/AmberIndex.Tests/Docs/LayersSnippets.cs#edit-then-read)]

`TokenSet.Rename` and `TokenSet.Move` edit every layer at once and raise one set of events (see [Editing and saving](editing.md)).
