# AmberIndex

AmberIndex is a .NET library for [DTCG design token](https://www.w3.org/community/reports/design-tokens/CG-FINAL-format-20251028/) files, so every tool and game runtime that shares a token file agrees on what it means.

## One value, many systems

One value in a standards-based token file can drive behavior across several systems and projects at once. AmberIndex is the shared, standards-following source of truth they all read.

For example, a single water "submersion" `number` in a DTCG token file could, all at once:

- set the water-reflection shader parameter in [ShadowDusk](https://github.com/kaltinril/ShadowDusk),
- set the resistance a character moves against in the game, and
- tell the AnimationEditor when to switch to the swimming animation.

Change the value once, and every system that reads it follows. Because the systems that read a file are not all known in advance, AmberIndex follows the DTCG standard instead of any one tool's needs.

## The format is the spec

AmberIndex follows the [DTCG Format Module 2025.10](https://www.w3.org/community/reports/design-tokens/CG-FINAL-format-20251028/) and defines no file format of its own. Token files stay plain DTCG files that any other DTCG tool can read.

## API reference

The [API reference](xref:AmberIndex) is generated from the library's XML documentation, so it lists exactly the public types the package contains.

## Source

The source, the design and the phase plans are on [GitHub](https://github.com/kaltinril/AmberIndex). AmberIndex is MIT licensed.
