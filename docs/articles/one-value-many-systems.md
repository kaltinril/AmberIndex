# One value, many systems

One value in a token file can drive several systems at once, in different projects, without those systems knowing about each other. AmberIndex is the shared reader they all go through, so they all agree on what the value is.

Take water. One `number`, how far a character is submerged, can at once set the strength of a water-reflection shader, slow the character down, and tell the animation system when to switch to swimming. The switch point is a `number` too, so the file stays within the official DTCG types:

[!code-json[](examples/water.tokens.json)]

## Each system reads the same path

Each system reads `Water.Submersion` from the same `TokenSet` and does its own thing with it:

[!code-csharp[](../../tests/AmberIndex.Tests/Docs/ManySystemsSnippets.cs#consumers)]

Loaded with the file above:

[!code-csharp[](../../tests/AmberIndex.Tests/Docs/ManySystemsSnippets.cs#shallow)]

## Change the value once

A level with a deep lake overrides just that value with a layer of its own:

[!code-json[](examples/deep-lake.tokens.json)]

Every system follows, and none of them changes:

[!code-csharp[](../../tests/AmberIndex.Tests/Docs/ManySystemsSnippets.cs#deep)]

The same works across projects: a shader tool, the game and an animation editor that load the same token file through AmberIndex read the same value, resolved the same way, aliases and layers included. Because nobody knows in advance which systems will read a file, AmberIndex follows the DTCG standard rather than any one tool's needs.

> Each system can also hold a cached handle (`tokens.Single(path)`) for per-frame reads, and reload the file with `TokenSet.Reload` (or `ApplyPendingChanges` with a `TokenFileWatcher` on desktop): handles update in place and the `Changed` event lists exactly what changed, so every system updates the moment the file changes, each reacting once.
