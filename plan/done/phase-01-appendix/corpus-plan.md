# Phase 01 appendix: round-trip corpus plan

> Phase 01, feature F01.6 (task T01.6.2). Plan appendix; the design doc ([../../../design-token-library.md](../../../design-token-library.md)) stays the source of truth for scope, [../../../project_decisions.md](../../../project_decisions.md) (Testing) for what was chosen, and [../../../project_rules.md](../../../project_rules.md) (Testing) for the folder and naming convention.

The corpus is every token file the tests load. Each one must load, be used (values read, resolved, listed, handles created) and save byte-identical with no edits, on `net10.0` and on the `net48` `netstandard2.0` host, compared as raw bytes, never as parsed JSON (Phase 03, T03.1.1). A file that does not parse still saves its original bytes (object model, section 2), so unloadable files belong in the corpus too. A new shape found in the wild joins it.

## 1. Layout

All fixtures live under `tests/AmberIndex.Tests/Fixtures/`, are `-text` in `.gitattributes` and are embedded into the test assembly (every file except `README.md` and `.gitkeep`), so a new file needs no csproj edit.

| Folder | Holds | Licence |
|---|---|---|
| `Fixtures/` (root) | Hand-made shape fixtures (section 2) | MIT (AmberIndex) |
| `Fixtures/Edits/` | Edit before/after pairs, `<name>.before.tokens.json` and `<name>.after.tokens.json` (Phase 03) | MIT (AmberIndex) |
| `Fixtures/Numbers/` | Golden number tables, `numbers-parse.txt` and `numbers-format.txt` (Phases 02 and 03; research section 4.2) | MIT (AmberIndex) |
| `Fixtures/dtcg-test-suite/` | The official DTCG test suite's Format Module fixtures and manifest (section 3) | W3C 3-clause BSD |
| `Fixtures/terrazzo/` | Real-world files from Terrazzo's test fixtures (section 4) | MIT (Terrazzo and upstream) |
| `Fixtures/exports/` | Design-tool exports of AmberIndex-authored content (section 5) | MIT (AmberIndex content) |
| `Fixtures/animation-editor/` | The AnimationEditor's real token files, only if Victor shares them (section 6) | As Victor grants, recorded per file |

Every third-party folder has a `README.md` with the source URL, the pinned commit, the full licence text and the attribution. A licence file must not be named anything but `README.md`, because every other file in the folder is embedded and enumerated as a fixture.

## 2. Hand-made shape fixtures

Source: written by AmberIndex as exact bytes (from a script or a hex-aware editor, never re-saved by a formatter). Licence: MIT. Owner: the phase that first needs the shape; Phase 03's T03.1.1 needs all of them. Names describe the shape. Content uses official DTCG types only, except where the shape is the non-standard or unknown type itself.

| File | Shape it pins | Status |
|---|---|---|
| `number-lf-2space.tokens.json` | LF, two-space indent, final newline, no BOM | exists |
| `number-crlf-4space-bom-no-final-newline.tokens.json` | CRLF, four-space indent, UTF-8 BOM, no final newline | exists |
| `tabs-lf.tokens.json` | Tab indentation | exists |
| `mixed-line-endings.tokens.json` | LF, CRLF and CR in one file | exists |
| `cr-only.tokens.json` | Classic Mac CR line endings | exists |
| `lf-no-final-newline.tokens.json` | LF without a final newline | exists |
| `bom-lf.tokens.json` | UTF-8 BOM with LF | exists |
| `minified-one-line.tokens.json` | Whole file on one line, no whitespace | exists |
| `trailing-whitespace.tokens.json` | Spaces and tabs at line ends and blank lines with whitespace | exists |
| `numbers-unusual.tokens.json` | `1e3`, `1E3`, `1e+3`, `-0`, `0.0`, `1.50`, `1e-7`, a 30-digit mantissa, `5e-324` | exists |
| `number-out-of-range.tokens.json` | `1e400` (`NumberOutOfRange`, still round-trips) | exists |
| `strings-escapes.tokens.json` | `é`, `\/`, escaped surrogate pairs, raw non-ASCII, in names and values | exists |
| `comments-line-and-block.tokens.json` | `//` and `/* */` comments in every position the reader accepts (D-03) | exists |
| `trailing-commas.tokens.json` | Trailing commas in objects and arrays (D-03) | exists |
| `note-member-comment.tokens.json` | A plain `"comment"` member in a group and in a token (D-03) | exists |
| `duplicate-keys.tokens.json` | Repeated member names, last wins (D-07) | exists |
| `unknown-and-nonstandard-types.tokens.json` | `boolean`, `string` and a vendor `$type`, kept raw | exists |
| `unknown-dollar-members.tokens.json` | `$foo`, `$defs`, and a root `$schema` (A09) | exists |
| `extensions-long.tokens.json` | Long, deeply nested `$extensions` with arrays and every JSON value kind | exists |
| `key-order-unusual.tokens.json` | `$value` before `$type`, `$type` last, metadata between children | exists |
| `aliases-ref-extends-root.tokens.json` | Alias chains, `$ref` pointers, `$extends`, `$root` tokens | exists |
| `deep-nesting.tokens.json` | Groups nested close to the default `MaxDepth` (64) | exists |
| `empty-object.tokens.json` | `{}` with a final newline | added with F03.9: `TokenDocument.Create()`'s output, and with the before file of `Edits/create-add` the only fixtures `TreeSpanTests` lets hold no member |
| `unloadable-comment-before-colon.tokens.json` | `{"a" /*c*/ : 1}`: `MalformedJson` (D-03 caveat), saves its original bytes | covered inline in `RoundTrip/SaveRoundTripTests.cs` (the shared fixture helpers parse every fixture) |
| `unloadable-line-comment-u2028.tokens.json` | A `//` comment containing U+2028: `MalformedJson`, saves its original bytes | covered inline in `RoundTrip/SaveRoundTripTests.cs` (the shared fixture helpers parse every fixture) |

## 3. DTCG test suite

| Item | Value |
|---|---|
| Source | [design-tokens/community-group `test-suite/`](https://github.com/design-tokens/community-group/tree/882ebd6716abef9a46d8ef5fb12e82009d6cee2e/test-suite) |
| Pinned commit | `882ebd6716abef9a46d8ef5fb12e82009d6cee2e` (the commit the conformance matrix was checked against) |
| Files | The 220 Format Module 2025.10 fixtures (93 positive, 127 negative) in their upstream folders, plus the Format manifest. The 30 Resolver Module fixtures wait for Phase 17. The manifest is the per-file inventory: id, positive or negative, purpose, input file |
| Licence | Repository `LICENSE.md`: test suites under the W3C 3-clause BSD License (reports under the W3C Software and Document License); keep the copyright and licence notice |
| Formatting | Uniform (LF, two-space indent): adds structural breadth, not formatting variety |
| Used by | Round trip (every file, negatives included, since a DTCG error never blocks saving); conformance (Phase 02, T02.10.2, with an expected-error-kind table beside the files; matrix section T01.1.3) |

## 4. Terrazzo real-world files

| Item | Value |
|---|---|
| Source | [terrazzoapp/terrazzo](https://github.com/terrazzoapp/terrazzo/tree/f4418d2818c3f89f791dc8bd3e7eafe6e77dd6c2) |
| Pinned commit | `f4418d2818c3f89f791dc8bd3e7eafe6e77dd6c2` |
| Files | `packages/plugin-vanilla-extract/test/fixtures/github-primer-legacy/github-primer.tokens.json` (GitHub Primer, `$schema`, `$extensions.modes`); `packages/plugin-vanilla-extract/test/fixtures/figma-sds-legacy/figma-sds.tokens.json` (Figma Simple Design System); `packages/cli/test/fixtures/format/input.json` (ends with LF; its sibling `want.json` is the one without a final newline); and a few small `tokens.json` files from the `plugin-css`, `plugin-tailwind` and `plugin-token-listing` fixtures, chosen for formatting or structure the corpus lacks. Each file keeps its upstream path under `Fixtures/terrazzo/` |
| Licence | MIT, "Copyright (c) 2021 Drew Powers" (Terrazzo); the Primer and SDS content is MIT upstream (`primer/primitives`, `figma/sds`). Keep both notices |
| Why | The largest real-world DTCG files available; their legacy and non-standard forms (`boolean`, `string`, older shapes) are what lenient round-tripping must survive. They load with warnings or errors, and still save byte-identical |
| Used by | Round trip (Phase 03, T03.1.1); Phase 14 load benchmarks |

Terrazzo's parser tests are inline TypeScript objects, not files; selected cases are ported as AmberIndex tests with attribution (matrix section T01.1.3), not vendored.

## 5. Design-tool exports

| Item | Value |
|---|---|
| Source | AmberIndex-authored sample content exported by a design tool's DTCG export (for example Tokens Studio for Figma or Penpot), by whoever has the tool |
| Licence | MIT: the content is ours; the README records the tool and version |
| Status | Collected when a tool is at hand; not blocking any phase |

## 6. AnimationEditor files

Only if Victor shares them (Phase 02 Decisions; Phase 14 benchmarks). Each file's permission and licence are recorded in the folder README when shared. Until then the folder does not exist.

## 7. Vendoring procedure

Never copy from a working-tree checkout or download single files through a browser: on a `core.autocrlf=true` machine a checkout rewrites LF to CRLF (observed while preparing the conformance matrix), and the corpus would test the rewrite.

```bash
# In a scratch directory outside the AmberIndex working tree.
git clone --bare https://github.com/design-tokens/community-group.git dtcg.git
mkdir out
git -C dtcg.git -c core.autocrlf=false archive --format=tar 882ebd6716abef9a46d8ef5fb12e82009d6cee2e test-suite | tar -x -C out

# Verify: every extracted file's blob hash equals the one in the pinned tree.
git -C dtcg.git ls-tree -r 882ebd6716abef9a46d8ef5fb12e82009d6cee2e test-suite   # expected blob ids
git hash-object --no-filters out/test-suite/<path>                                 # must match, file by file
```

`--no-filters` matters: without it `hash-object` applies the local `core.autocrlf` conversion before hashing and could hide a rewrite. Copy the verified files into the fixture folder, then confirm `git ls-files --eol` shows them as `-text` with their upstream endings. The same steps apply to Terrazzo at its pinned commit. Phase 03's corpus-drift guard (T03.1.3) catches any later change to the committed bytes.
