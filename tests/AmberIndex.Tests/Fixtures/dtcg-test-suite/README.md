# DTCG test suite (vendored)

The official Design Tokens Community Group test suite's **Format Module 2025.10** fixtures and their manifest,
copied byte for byte from upstream. Every file here except this README is embedded into the test assembly.
Never edit, re-save or re-format these files, and never change their line endings; re-vendor instead (below).

| Item | Value |
|---|---|
| Upstream | <https://github.com/design-tokens/community-group/tree/882ebd6716abef9a46d8ef5fb12e82009d6cee2e/test-suite> |
| Pinned commit | `882ebd6716abef9a46d8ef5fb12e82009d6cee2e` (2026-09-08) |
| Upstream path | `test-suite/tests/2025.10/format/` is vendored as `dtcg-test-suite/tests/2025.10/format/` (folder `test-suite/` renamed `dtcg-test-suite/`, everything below it unchanged) |
| Files | 221: the Format manifest `tests/2025.10/format/manifest.json` and the 220 fixtures it lists (93 under `positive/`, 127 under `negative/`) |
| Licence | W3C 3-clause BSD License (test suites); full text below |
| Vendored | 2026-11-29 |
| Recorded hashes | `tests/AmberIndex.Tests/Support/VendoredFixtures.cs` (length and git blob id of every file, from upstream `git ls-tree`) |
| Checked by | `RoundTrip/VendoredFixtureTests.cs`, on every test target |

The manifest gives each test's id, type (`PositiveEvaluationTest` or `NegativeEvaluationTest`), name, purpose,
input file (relative to the manifest's folder) and features. The suite judges files valid or invalid only; it
states no expected values or error kinds. Every file, the negative ones included, is well-formed JSON.

## Not vendored

- `test-suite/tests/2025.10/resolver/` (the 30 Resolver Module fixtures and their `manifest.json`): they wait for
  Phase 17 (`plan/done/phase-01-appendix/corpus-plan.md`, section 3).
- `test-suite/tests/2025.10/manifest.json`: the top-level index; it points at the resolver manifest, which is not
  vendored.
- `test-suite/README.md`, `CONTRIBUTING.md`, `package.json`: upstream project files, not fixtures (and a
  `README.md` here is the licence file, so it must not be embedded).

## Licence

The repository's `LICENSE.md` at the pinned commit reads, in full:

> All Reports in this Repository are licensed by Contributors
> under the
> [W3C Software and Document License](https://www.w3.org/Consortium/Legal/2015/copyright-software-and-document).
>
> Contributions to Specifications are made under the
> [W3C CLA](https://www.w3.org/community/about/agreements/cla/).
>
> Contributions to Test Suites and Other Software are made under the
> [W3C 3-clause BSD License](https://www.w3.org/Consortium/Legal/2008/03-bsd-license.html)

Copyright the contributors to the Design Tokens Community Group repository
(<https://github.com/design-tokens/community-group>). These test-suite files are used under the W3C 3-clause BSD
License, whose text (<https://www.w3.org/Consortium/Legal/2008/03-bsd-license.html>, in effect since 20 August
2008) is:

> Redistribution and use in source and binary forms, with or without modification, are permitted provided that
> the following conditions are met:
>
> - Redistributions of works must retain the original copyright notice, this list of conditions and the
>   following disclaimer.
> - Redistributions in binary form must reproduce the original copyright notice, this list of conditions and the
>   following disclaimer in the documentation and/or other materials provided with the distribution.
> - Neither the name of W3C nor the names of its contributors may be used to endorse or promote products derived
>   from this work without specific prior written permission.
>
> THIS SOFTWARE IS PROVIDED BY THE COPYRIGHT HOLDERS AND CONTRIBUTORS "AS IS" AND ANY EXPRESS OR IMPLIED
> WARRANTIES, INCLUDING, BUT NOT LIMITED TO, THE IMPLIED WARRANTIES OF MERCHANTABILITY AND FITNESS FOR A
> PARTICULAR PURPOSE ARE DISCLAIMED. IN NO EVENT SHALL THE COPYRIGHT OWNER OR CONTRIBUTORS BE LIABLE FOR ANY
> DIRECT, INDIRECT, INCIDENTAL, SPECIAL, EXEMPLARY, OR CONSEQUENTIAL DAMAGES (INCLUDING, BUT NOT LIMITED TO,
> PROCUREMENT OF SUBSTITUTE GOODS OR SERVICES; LOSS OF USE, DATA, OR PROFITS; OR BUSINESS INTERRUPTION) HOWEVER
> CAUSED AND ON ANY THEORY OF LIABILITY, WHETHER IN CONTRACT, STRICT LIABILITY, OR TORT (INCLUDING NEGLIGENCE OR
> OTHERWISE) ARISING IN ANY WAY OUT OF THE USE OF THIS SOFTWARE, EVEN IF ADVISED OF THE POSSIBILITY OF SUCH
> DAMAGE.

## How these bytes were copied

Never copy from a working-tree checkout or a browser download: on a `core.autocrlf=true` machine a checkout
rewrites LF to CRLF and the corpus would test the rewrite. The files came straight from git objects:

```bash
# In an empty scratch directory outside the AmberIndex working tree.
C=882ebd6716abef9a46d8ef5fb12e82009d6cee2e
git clone --bare https://github.com/design-tokens/community-group.git dtcg.git
mkdir out
git -C dtcg.git -c core.autocrlf=false archive --format=tar $C test-suite/tests/2025.10/format | tar -x -C out

# Verify every extracted file against the pinned tree (--no-filters: hash the raw bytes, no autocrlf).
git -C dtcg.git ls-tree -r -l $C test-suite/tests/2025.10/format |
  while IFS=$'\t' read -r meta path; do
    set -- $meta
    [ "$3" = "$(git hash-object --no-filters "out/$path")" ] || echo "MISMATCH $path"
  done

# Copy into the fixture folder.
cp -r out/test-suite/tests <AmberIndex>/tests/AmberIndex.Tests/Fixtures/dtcg-test-suite/
```

## Re-vendoring (moving to a newer upstream commit)

1. Run the steps above with the new commit in `C`, after deleting `dtcg-test-suite/tests/` (keep this README).
2. Regenerate the `DtcgTestSuite` rows in `tests/AmberIndex.Tests/Support/VendoredFixtures.cs` from upstream, not
   from the copied files (row order does not matter):

   ```bash
   git -C dtcg.git ls-tree -r -l $C test-suite/tests/2025.10/format |
     awk -F'\t' '{ split($1, m, " "); sub(/^test-suite\//, "", $2);
                   printf "        new(\"dtcg-test-suite/%s\", %d, \"%s\"),\n", $2, m[4], m[3] }'
   ```

3. Update the commit, date and file counts in this README and in the `VendoredFixtures` doc comment, and the
   positive and negative counts asserted in `VendoredFixtureTests`.
4. Check `git ls-files --eol tests/AmberIndex.Tests/Fixtures/dtcg-test-suite` shows `attr/-text` and the upstream
   endings, then run the full `dotnet test`.
