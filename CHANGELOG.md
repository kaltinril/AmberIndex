# Changelog

All notable changes to this project will be documented in this file.

The format is based on [Keep a Changelog](https://keepachangelog.com/en/1.1.0/),
and this project adheres to [Semantic Versioning](https://semver.org/spec/v2.0.0.html).

## [Unreleased]

### Added

- MIT licence (`LICENSE`).
- Solution scaffold: `AmberIndex.slnx`, the core project (`netstandard2.0;net10.0`), tests on `net10.0` and a `net48` `netstandard2.0` host, byte-exact fixture pipeline, Native AOT smoke project and CI workflow.
- Core package metadata (tags, package README, symbols package, package validation) and build gates: banned-API list (`BannedSymbols.txt`), public API tracking (`PublicAPI.*.txt`), culture and string-comparison analyzers as errors, and internal `netstandard2.0` polyfills.
- CI: Native AOT smoke on `osx-arm64` as well as `win-x64` and `linux-x64`, a trimmed `browser-wasm` publish smoke, and a check that the package depends only on `System.Text.Json` (on `netstandard2.0`).
- Benchmark harness (`benchmarks/AmberIndex.Benchmarks`, BenchmarkDotNet) for the number parser and formatter, `RawTokenValue`, `TokenPath` and `TokenDocument.Load` (synthetic files, a commented file and the Primer fixture, against a `JsonDocument` parse), on `net10.0` and the `netstandard2.0` asset.
- Round-trip corpus: the DTCG test suite's Format Module 2025.10 fixtures and selected Terrazzo real-world token files, vendored byte for byte from pinned upstream commits, with tests that check every file against its upstream git blob id.
- Corpus-drift guard: every other fixture's SHA-256 is recorded in `tests/AmberIndex.Tests/Fixtures/fixtures.sha256`, and a test fails, naming the fixture, when one changes on disk (for example an editor converts its line endings), disappears or is added without an entry. `eng/Update-FixtureManifest.ps1` records new fixtures and refuses changed ones without `-AcceptChanges`.
- Internal formatting inference for new text (F03.4): the indent unit, line ending, colon spacing, compact or expanded layout and trailing-comma style of a token file, per document and per insertion point (the container's own members win over the file), read from the file's bytes for the structural edits to copy.
- Internal number parser and formatter used identically on every target (D-08): correctly rounded parsing straight to `double` or `float`, and shortest round-trip formatting in the ECMAScript `Number::toString` layout, including the UTF-8 number text the writer will splice into a document (NaN and infinities are refused).
- `RawTokenValue` and `RawValueKind`: a token value's exact UTF-8 source text (`Utf8`, `GetRawText()`, `Type`, `Kind`), a no-copy view over the document's immutable source buffer.
- `TokenPath`: a token's dotted path (`color.accent.$root`) with ordinal, case-sensitive equality, allocation-free segment enumeration, and parsing from dot paths and `{a.b}` alias text under the DTCG 2025.10 name rules.
- Docs site skeleton (`docs/`, docfx): a landing page and an API reference generated from the XML doc comments, built in CI with docfx warnings (including broken links between pages) as errors.
- Value types for the single-value DTCG types, with internal parsers from a token's raw value (not yet reachable from a token set): `TokenDimension` (`px`, `rem`, `ToPixels`), `TokenDuration` (`ms`, `s`, `ToTimeSpan`), `TokenColor` (every Color Module color space, `none` components, alpha, hex fallback), `TokenFontWeight`, `TokenFontFamily` and `TokenCubicBezier`.
- Value types for the composite DTCG types, with internal parsers that reuse the single-value parsers and list each reference inside a value for the resolver (not yet reachable from a token set): `TokenStrokeStyle` (keyword or dash pattern and line cap), `TokenBorder`, `TokenTransition`, `TokenShadow` (one or more `TokenShadowItem`s, with `inset`), `TokenGradient` (`TokenGradientStop`s, positions clamped to [0, 1]) and `TokenTypography`.
- `TokenDocument.Load` from a `Stream` (read fully without seeking), a `string` or UTF-8 bytes, with optional `TokenLoadOptions` (`Strict`). The exact input bytes are kept, including a UTF-8 BOM. Content problems never throw: they are `TokenError` entries in `TokenDocument.Errors` (kind, severity, path, message, 1-based line and UTF-16 column) for malformed JSON, a missing or non-object root, invalid UTF-8, UTF-16/UTF-32 input and nesting deeper than 64 levels. JSON comments and trailing commas load and are kept; only `Strict` reports them.
- `TokenDocument.Load` reads the document tree: groups, tokens (including `$root`) and `$ref` reference objects with their dot paths and the exact source span of every key and value. New `TokenErrorKind` values, each reported with the path of its token or group: `DuplicateKey` (every occurrence kept, the last one used), `InvalidName` (`{`, `}` or `.` in a name), `CaseOnlyNameCollision` and `EmptyName` (always warnings), `ValueAndChildren`, `InvalidRootToken`, `IncompleteToken` (a warning), `InvalidMember` (a plain note member such as `"comment"`, kept; the message points to `$description` and `$extensions`), `UnknownProperty` (an unknown `$` member, kept; the root's `$schema` is accepted silently) and `InvalidPropertyValue` (a `$description`, `$deprecated` or `$extensions` of the wrong JSON kind). Recoverable ones are warnings that `Strict` makes errors. A name or string written with an escaped unpaired surrogate (`"\ud800"`) is reported as `InvalidUtf8` at its token or group, and the rest of the file loads. Under `Strict`, a comment or trailing comma is reported with the path of the token or group it sits in.
- `TokenDocument.GetExtraMembers(path)`, `TokenMember` and `TokenMemberKind`: the unknown `$` properties and note members of a token or group, exactly as written.
- `TokenDocument.Save(Stream)`, `ToUtf8Bytes()` and `ToString()`: an unedited document writes back exactly the bytes it was loaded from (indentation, key order, number text, line endings, BOM, comments, trailing commas, duplicate and unknown members), including a document that could not be read.
- `TokenDocument.SetValue(path, value)` for `number` tokens (`double`, `float`, `int` and `long` overloads): replaces only the text of the token's `$value`, written as the shortest text that reads back as the same value, identical on every target framework (`0.35`, `140`, `1e+21`; `0.1f` as `0.1`). Each edit returns a `TokenEditResult`; a refused edit leaves the document unchanged and reports why, with the new `TokenErrorKind` values `PathNotFound`, `MissingType`, `TypeMismatch` and `NumberOutOfRange`, or `DuplicateKey` for a duplicated path. `TokenDocument.Version` counts the applied edits that changed the text.

### Changed

- `TokenDocument.Load` from a seekable `Stream` sizes its buffer from the stream's remaining length, so it allocates about the file once (as the span and string loads do) instead of 3 to 5 times its size; non-seekable streams and streams whose length is wrong or refused still load exactly their bytes.
- Faster number reading and writing: short decimals parse with exact 128-bit integer arithmetic and common values format without `BigInteger`, about 2 to 7 times faster with no allocation beyond the result string; results are identical bit for bit (checked against the exact path).
- Plan: multi-target `netstandard2.0;net10.0` (`netstandard2.0` for Unity and other older runtimes), with tests on `net10.0` and a `net48` `netstandard2.0` host.
- Plan: official DTCG types only. `number` resolves first and the other official types follow in a fixed order; `boolean` and `string` move to a later non-standard extensions phase.
- Plan: override layers merge as the DTCG Resolver Module 2025.10 defines; JSON comments and trailing commas are accepted by default and rejected under `Strict`.
- Plan: the Phase 01 design decisions are settled: the public API is pinned with PublicApiAnalyzers, the platform rules are enforced with BannedApiAnalyzers, package names and metadata are fixed, versions follow SemVer from a first `0.1.0-preview.1` prerelease, and the test layout and round-trip corpus are planned.
- Plan: the first milestone is the first prerelease NuGet package plus a consumer spike; Victor owns the AnimationEditor's adoption. The editor starts minimal, and reflection-based conversion and mapping will ship only in a separate, optional `AmberIndex.Reflection` package that is not for Native AOT or IL2CPP; the core stays reflection-free.
- Plan: the nesting limit stays 64 levels by default, since the DTCG spec sets none; an option to raise it is planned.
- Plan: Phase 01 (Design) is complete. Victor, the design doc's author, reviews owner-approved work after the fact by opening GitHub issues; no plan item waits for his sign-off.

### Fixed

- `TokenDocument.Load` reports `MalformedJson` when a JSON comment stands where a comma or a value is missing (`{"a": 1 /* c */ "b": 2}`, `{"a": /* c */ }`), which `Utf8JsonReader` accepts when comments are read; such a file used to load with no error, or only `StrictJsonViolation` under `Strict`.
