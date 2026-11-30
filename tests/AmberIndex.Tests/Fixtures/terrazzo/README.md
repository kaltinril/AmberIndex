# Terrazzo real-world token files (vendored)

Real-world DTCG token files from Terrazzo's plugin and CLI test fixtures, copied byte for byte from upstream for
the round-trip corpus. Every file here except this README is embedded into the test assembly. Never edit, re-save
or re-format these files, and never change their line endings; re-vendor instead (below).

| Item | Value |
|---|---|
| Upstream | <https://github.com/terrazzoapp/terrazzo/tree/f4418d2818c3f89f791dc8bd3e7eafe6e77dd6c2> |
| Pinned commit | `f4418d2818c3f89f791dc8bd3e7eafe6e77dd6c2` (2026-11-29) |
| Upstream path | Each file keeps its upstream repository path under `terrazzo/` |
| Files | 9 (listed below) |
| Licence | MIT (Terrazzo); the Primer and Figma SDS content is also MIT upstream. All notices below |
| Vendored | 2026-11-29 |
| Recorded hashes | `tests/AmberIndex.Tests/Support/VendoredFixtures.cs` (length and git blob id of every file, from upstream `git ls-tree`) |
| Checked by | `RoundTrip/VendoredFixtureTests.cs`, on every test target |

They contain Terrazzo-only, legacy and non-standard forms (`boolean`, `string`, `$extensions.mode`), which is the
point: lenient loading must survive them and saving must return the same bytes. They are not spec verdicts.

## Files

| File (under `terrazzo/`) | Bytes | Why it is in the corpus |
|---|---|---|
| `packages/plugin-vanilla-extract/test/fixtures/github-primer-legacy/github-primer.tokens.json` | 164,899 | GitHub Primer tokens: the largest real-world file; root `$schema`, `$extensions.mode`, non-ASCII text |
| `packages/plugin-vanilla-extract/test/fixtures/figma-sds-legacy/figma-sds.tokens.json` | 52,461 | Figma Simple Design System tokens |
| `packages/cli/test/fixtures/format/input.json` | 16,763 | Input of Terrazzo's `format` command test (at this commit it ends with a newline) |
| `packages/plugin-css/test/fixtures/mulitiple-outputs/src/breakpoints.json` | 759 | Four-space indentation with LF and no BOM (the hand-made four-space fixture is CRLF with a BOM); `$schema` 2025.10 |
| `packages/plugin-css/test/fixtures/option-mode-selectors-chained-selector/tokens.json` | 2,451 | LF with no final newline; long float components; `$extensions.mode` |
| `packages/plugin-css/test/fixtures/mode-type-boolean/tokens.json` | 212 | Non-standard `boolean` type, with an alias to a `boolean` token |
| `packages/plugin-css/test/fixtures/mode-type-string/tokens.json` | 145 | Non-standard `string` type, with an alias to a `string` token |
| `packages/plugin-css/test/fixtures/type-typography-sibling-alias-legacy/tokens.json` | 1,264 | A `$root` typography token whose sub-values alias its sibling tokens |
| `packages/plugin-tailwind/test/fixtures/descriptions/tokens.json` | 1,350 | Single-line inline objects and arrays; `\n` escapes and comment-like `/* ... */` text inside strings |

All nine are LF, two-space indented except where noted, without a BOM, and well-formed JSON.

## Not vendored

- `packages/plugin-token-listing/test/fixtures/**/tokens.json` and `figma-sds-legacy.tokens.json`: byte
  duplicates (same blob ids) of `plugin-css` fixtures or of the vendored SDS file, so they add nothing.
- `packages/plugin-tailwind/test/fixtures/legacy-modes/tokens.json` and `packages/plugin-css/test/fixtures/cli-watch/tokens.json`
  (about 165 KB each): the same shapes the Primer file already covers.
- `*.resolver.json` files: DTCG Resolver Module documents, which v1 does not read.
- Terrazzo's parser tests (`packages/parser/test/*.test.ts`): inline TypeScript objects, not files; selected cases
  are ported as AmberIndex tests with attribution instead (`plan/done/phase-01-appendix/dtcg-conformance-matrix.md`,
  T01.1.3).

## Licences

### Terrazzo

Repository `LICENSE` at the pinned commit. The packages the files come from carry the same MIT text with their own
copyright lines: "Copyright (c) 2024 Drew Powers" (`packages/cli`, `packages/plugin-css`,
`packages/plugin-tailwind`) and "Copyright (c) 2025 Drew Powers" (`packages/plugin-vanilla-extract`).

```text
MIT License

Copyright (c) 2021 Drew Powers

Permission is hereby granted, free of charge, to any person obtaining a copy
of this software and associated documentation files (the "Software"), to deal
in the Software without restriction, including without limitation the rights
to use, copy, modify, merge, publish, distribute, sublicense, and/or sell
copies of the Software, and to permit persons to whom the Software is
furnished to do so, subject to the following conditions:

The above copyright notice and this permission notice shall be included in all
copies or substantial portions of the Software.

THE SOFTWARE IS PROVIDED "AS IS", WITHOUT WARRANTY OF ANY KIND, EXPRESS OR
IMPLIED, INCLUDING BUT NOT LIMITED TO THE WARRANTIES OF MERCHANTABILITY,
FITNESS FOR A PARTICULAR PURPOSE AND NONINFRINGEMENT. IN NO EVENT SHALL THE
AUTHORS OR COPYRIGHT HOLDERS BE LIABLE FOR ANY CLAIM, DAMAGES OR OTHER
LIABILITY, WHETHER IN AN ACTION OF CONTRACT, TORT OR OTHERWISE, ARISING FROM,
OUT OF OR IN CONNECTION WITH THE SOFTWARE OR THE USE OR OTHER DEALINGS IN THE
SOFTWARE.
```

### GitHub Primer (`github-primer.tokens.json` content)

From <https://github.com/primer/primitives>; licence read from its `LICENSE` at commit
`47736486bf67b2a14ba1ada61fa0f57af29bb875`. The permission and disclaimer text is identical to the Terrazzo text
above; the notice is:

```text
The MIT License (MIT)

Copyright (c) 2018 GitHub Inc.
```

### Figma Simple Design System (`figma-sds.tokens.json` content)

From <https://github.com/figma/sds>; licence read from its `LICENSE` at commit
`05525f75192a3aa5d5690c5e41277ebd19d2efe1`. The permission and disclaimer text is identical to the Terrazzo text
above; the notice is:

```text
MIT License

Copyright (c) 2024 Figma
```

## How these bytes were copied

Never copy from a working-tree checkout or a browser download: on a `core.autocrlf=true` machine a checkout
rewrites LF to CRLF and the corpus would test the rewrite. The files came straight from git objects:

```bash
# In an empty scratch directory outside the AmberIndex working tree.
T=f4418d2818c3f89f791dc8bd3e7eafe6e77dd6c2
FILES="packages/plugin-vanilla-extract/test/fixtures/github-primer-legacy/github-primer.tokens.json
packages/plugin-vanilla-extract/test/fixtures/figma-sds-legacy/figma-sds.tokens.json
packages/cli/test/fixtures/format/input.json
packages/plugin-css/test/fixtures/mulitiple-outputs/src/breakpoints.json
packages/plugin-css/test/fixtures/option-mode-selectors-chained-selector/tokens.json
packages/plugin-css/test/fixtures/mode-type-boolean/tokens.json
packages/plugin-css/test/fixtures/mode-type-string/tokens.json
packages/plugin-css/test/fixtures/type-typography-sibling-alias-legacy/tokens.json
packages/plugin-tailwind/test/fixtures/descriptions/tokens.json"
git clone --bare --filter=blob:none https://github.com/terrazzoapp/terrazzo.git terrazzo.git
mkdir out
git -C terrazzo.git -c core.autocrlf=false archive --format=tar $T $FILES | tar -x -C out

# Verify every extracted file against the pinned tree (--no-filters: hash the raw bytes, no autocrlf).
git -C terrazzo.git ls-tree -r -l $T -- $FILES |
  while IFS=$'\t' read -r meta path; do
    set -- $meta
    [ "$3" = "$(git hash-object --no-filters "out/$path")" ] || echo "MISMATCH $path"
  done

# Copy into the fixture folder.
cp -r out/packages <AmberIndex>/tests/AmberIndex.Tests/Fixtures/terrazzo/
```

## Re-vendoring (moving to a newer upstream commit, or adding a file)

1. Run the steps above with the new commit in `T` (and any added path in `FILES`), after deleting
   `terrazzo/packages/` (keep this README).
2. Regenerate the `Terrazzo` rows in `tests/AmberIndex.Tests/Support/VendoredFixtures.cs` from upstream, not from
   the copied files (row order does not matter):

   ```bash
   git -C terrazzo.git ls-tree -r -l $T -- $FILES |
     awk -F'\t' '{ split($1, m, " ");
                   printf "        new(\"terrazzo/%s\", %d, \"%s\"),\n", $2, m[4], m[3] }'
   ```

3. Update the commit, date and file table in this README and in the `VendoredFixtures` doc comment; re-check the
   upstream licence files.
4. Check `git ls-files --eol tests/AmberIndex.Tests/Fixtures/terrazzo` shows `attr/-text` and the upstream endings,
   then run the full `dotnet test`.
