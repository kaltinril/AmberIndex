# Phase 01: Design

> **Status**: In Progress

**Goal:** Every architectural choice the later phases depend on is settled and recorded, and an empty but green solution exists, so Phase 02 can start writing failing tests on day one. Every choice serves AmberIndex's reason to exist: one value in a standards-based (DTCG) token file drives behavior in several systems and consumer projects at once (for example one water "submersion" `number` read by ShadowDusk's shader, the game's movement code and the AnimationEditor), so the design follows the official spec, not any one consumer, and must not assume which values each consumer reads.

**Design doc:** Purpose; Requirements (all functional and platform requirements); DTCG spec coverage; Design (core types, API sketch, threading); Writing token files; Testing and prior art; Open questions.

**Depends on:** none.

**Can run in parallel with:** nothing; every other phase depends on this one. F01.9 (scaffold) can start as soon as the decision records it needs (target frameworks, layout, test host) are accepted.

## Scope

- Read the DTCG Format Module 2025.10 against the design doc and turn every MUST/SHOULD into a conformance matrix, recording the places where the spec itself is ambiguous.
- Design the object model (document tree, paths, values, errors, layers, handles) and the full public API shape, starting from the design doc's API sketch.
- Settle project and solution layout, multi-targeting (`netstandard2.0;net10.0`), packaging, testing strategy, the AOT/trimming strategy and the Unity (Mono and IL2CPP) constraints on `netstandard2.0`.
- Write the decision records the later phases need, each with a recommendation, and get the owner's answer.
- Scaffold the solution, test projects, AOT smoke project and a build-and-test CI workflow, with no product code.

### Out of scope

- Any parsing, resolving or writing code (Phases 02, 03, 07).
- The NuGet release pipeline and `/release` automation (Phase 16); this phase only fixes the package metadata decisions.
- Designing the editor UI, the object-to-token generator or the class mapper in detail (Phases 04, 05, 06). This phase only fixes the cross-cutting decisions they inherit (attribute home, generator packaging, reflection policy).

## Features

### F01.1 Spec conformance matrix

Map every normative statement of the DTCG Format Module 2025.10 to the phase and test category that covers it, so scope is traceable and nothing in the spec is silently skipped (design: DTCG spec coverage; Testing and prior art).

- [x] T01.1.1 Extract every MUST, MUST NOT, SHOULD and MAY from spec sections 4 to 9 into a table (section, rule, v1 behavior: enforced / reported / kept raw / out of scope, owning phase, test category). **Accept:** the table lives in `plan/phase-01-appendix/dtcg-conformance-matrix.md`; every section from 4 (file format) to 9 (composite types) has rows; the `dtcg-expert` agent has reviewed it against the spec text.
- [x] T01.1.2 Record the spec's own ambiguities with the behavior AmberIndex will adopt and Terrazzo's behavior beside it. Known so far: spec examples contain `//` and `/* */` comments and trailing commas that strict JSON forbids (section 4); duplicate member names are not addressed; section 6.6 says tools MAY support JSON Pointer while 6.6.2 and 7.1.2 say MUST; section 6.7.3's type precedence list omits the alias-target step that 5.2.2 includes; `$ref` is only described for same-document `#/` pointers; names that differ only by case are allowed but tools MAY warn. Decided: every ruling A03 to A30 in the matrix is adopted (`project_decisions.md`, Spec ambiguity rulings). **Accept:** each ambiguity has a recommended behavior and is either decided in `project_decisions.md` or listed in this phase's Open questions.
- [x] T01.1.3 Search for an existing DTCG conformance test set (the DTCG community-group repos, Terrazzo's test fixtures, Style Dictionary's DTCG tests) and record what exists, its licence, and whether it can be vendored as fixtures. **Accept:** the design doc's open question "Whether a DTCG conformance test set exists" is answered in `project_facts.md` with links and licences.

### F01.2 Object model

Design the in-memory model for one file and for a layered set (design: Design, core types; Writing token files, "Keep raw text").

- [ ] T01.2.1 Design the document tree: group and token nodes, member order, reserved members (`$value`, `$type`, `$description`, `$deprecated`, `$extensions`, `$extends`, `$ref`, `$root`), unknown members, and the source span (byte offset and length) of every key, value and member so the writer can edit in place. **Accept:** a type diagram and a short rationale in `plan/phase-01-appendix/object-model.md`; it shows how an unknown member and a raw-JSON value are kept without loss.
- [ ] T01.2.2 Design `TokenPath`: segment parsing from dot paths and `{a.b}` alias text, the `$root` segment, comparison (ordinal, case-sensitive per spec 5.1), and allocation-free lookup for per-frame reads. **Accept:** the appendix lists the parse rules, the invalid-name rules (leading `$`, `{`, `}`, `.`) and how a JSON Pointer maps to a path when it targets a whole token.
- [ ] T01.2.3 Design the resolved value model: `number` (stored as `double`, read as `Single`/`Double`/`Int32`) and raw JSON for every other type (official types not yet resolved, non-standard types such as `boolean`/`string`, vendor types), plus how a later phase adds a resolved type (the official types in Phase 10, the non-standard extensions in Phase 18) without breaking the API. **Accept:** the appendix shows the value representation and the extension point; the raw form is chosen (see D-04 in F01.8).
- [ ] T01.2.4 Design `TokenError`: path, kind, message, owning layer and document, line and column. Draft the full `TokenErrorKind` list with a severity class per kind (Error, Violation, StrictOnly or Advisory; `project_decisions.md`, Diagnostics and `Strict`); line and column are 1-based UTF-16 code units. Errors: `MalformedJson`, `NestingTooDeep`, `InvalidName`, `ValueAndChildren`, `InvalidRootToken`, `InvalidPropertyValue`, `MissingType`, `TypeMismatch`, `NumberOutOfRange`, `InvalidAliasSyntax`, `MissingAliasTarget`, `AliasToGroup`, `CircularAlias`, `InvalidPointer`, `MissingPointerTarget`, `MissingExtendsTarget`, `ExtendsTargetNotGroup`, `CircularExtends`, `DependsOnBrokenToken`. Warnings: `CaseOnlyNameCollision` (never a `Strict` error, spec 5.1), `IncompleteToken` (spec 6.5), `InvalidMember` (an error under `Strict`, D-03). Violations (a warning by default, an error under `Strict`; D-06, D-07): `StrictJsonViolation`, `UnknownProperty`, `UnknownType`, `DuplicateKey`. `ExternalReference` is an error (matrix A06). Accessor-only, never in `Errors`: `ConversionFailed`. The full list with spec citations is in `plan/phase-01-appendix/object-model.md`. **Accept:** each kind cites the spec section or design-doc line that makes it an error.
- [ ] T01.2.5 Design the immutable resolved snapshot a `TokenSet` publishes after each resolve, so readers on the game thread never see a half-applied reload and Phase 07 can diff old and new snapshots. **Accept:** the appendix describes snapshot contents, how handles point into it, and why a swap is atomic.

### F01.3 Public API shape

Turn the design doc's API sketch into a complete draft surface (design: Requirements 1 to 7; Design, API sketch).

- [ ] T01.3.1 Draft the full public surface of `TokenDocument`, `TokenSet`, `TokenHandle<T>`, `TokenError`, `TokenFileWatcher` and supporting types as C# signatures in a markdown appendix (no source files). **Accept:** `plan/phase-01-appendix/public-api-draft.md` exists; every member traces to a requirement in the design doc or is marked as needing owner approval.
- [ ] T01.3.2 Specify accessor semantics for every `Get*`/`TryGet*`: a missing path, a path of the wrong type, a raw (unresolved) type, `GetInt32` on a non-integral or out-of-range number, `GetSingle` precision loss, and the raw lookup. **Accept:** a table with one row per accessor and case, stating throw / return false / return value; the owner has confirmed the throw-versus-false split.
- [ ] T01.3.3 Specify the exception contract: which calls throw (handle creation for a missing path, null arguments, edits on a disposed set) and which never throw (load, reload, apply). **Accept:** the table is consistent with the design doc's "Errors never throw during a reload".
- [ ] T01.3.4 Specify the threading contract: what is safe to call concurrently, which thread events fire on, and what the watcher's thread may touch. **Accept:** matches the design doc's Threading paragraph; reviewed by `platform-compat`.
- [ ] T01.3.5 Choose how the public API is pinned against accidental change (for example `Microsoft.CodeAnalysis.PublicApiAnalyzers` with `PublicAPI.Shipped.txt`/`Unshipped.txt`, a build-only analyzer that adds no runtime dependency). **Accept:** decision recorded; Phase 16 inherits it for package validation.

### F01.4 Solution layout and multi-targeting

- [ ] T01.4.1 Fix the repository layout: `src/AmberIndex/` (core), `tests/AmberIndex.Tests/` with byte-exact fixtures under `tests/AmberIndex.Tests/Fixtures/`, `tests/AmberIndex.AotSmoke/`, and the reserved homes for later projects (`src/AmberIndex.Generators/`, `apps/AmberIndex.Editor*/`, `tools/AmberIndex.Cli/`, `benchmarks/`, `samples/`, `docs/`). **Accept:** layout table recorded in `project_facts.md` File Map once the scaffold exists.
- [x] T01.4.2 Decide the target framework list (see D-01): `netstandard2.0;net10.0`. **Accept:** decision recorded; `project_facts.md` Stack section no longer says "not yet settled".
- [x] T01.4.3 Decide how tests exercise the `netstandard2.0` build. Decided: `tests/AmberIndex.Tests` targets `net10.0;net48`; the `net48` target consumes the core's `netstandard2.0` asset with the real `System.Text.Json` package DLLs (forced onto the package's `netstandard2.0` asset, because NuGet otherwise picks its `lib/net462` build, which Unity does not use; see `plan/research/utf8jsonreader-spike.md`) on a .NET Framework class library close to Unity's Mono/IL2CPP one, and runs on Windows CI (optionally Mono on Linux). Rejected: forcing the `netstandard2.0` asset into a modern test process with `SetTargetFramework`, which would still run on CoreCLR with the in-box `System.Text.Json`. Command: `dotnet test --solution AmberIndex.slnx -c Release` runs both targets on Windows. **Accept:** decision recorded in `project_decisions.md` (Platforms and targets) with the command CI and the `local-test` skill run.
- [ ] T01.4.4 Decide the polyfill strategy for APIs missing on `netstandard2.0` (`#if NET` guards versus internal polyfills; no third-party polyfill package, since the core allows no dependency beyond `System.Text.Json`). **Accept:** decision recorded; lists the APIs known to need it (for example `Span`-based number formatting, nullable attributes, `UnsupportedOSPlatformAttribute`); library code compiles with a modern `LangVersion` on every target.
- [ ] T01.4.5 Measure the `netstandard2.0` dependency weight for Unity: list every DLL the pinned `System.Text.Json` package brings on `netstandard2.0`, its size, and known clashes with DLLs Unity or common Unity packages already ship (for example `System.Runtime.CompilerServices.Unsafe`). Confirm `Utf8JsonReader` alone covers the parser's needs (token positions for spans) and record that it does not reduce the DLL set, since it ships only inside the package. **Accept:** list and conclusion recorded in `project_facts.md`; feeds D-02 and D-04. Keeping the package is decided (`project_decisions.md`, Platforms and targets).

### F01.5 Packaging

- [ ] T01.5.1 Define NuGet metadata for the core package: ID `AmberIndex`, description, tags, icon (`AmberIndex-icon.svg` rendered to PNG), package README, licence expression `MIT`, repository URL, SourceLink, deterministic build, symbol package (`.snupkg`). **Accept:** metadata list recorded in this phase's Decisions; the repository URL is `https://github.com/kaltinril/AmberIndex` (decided, `project_decisions.md`).
- [ ] T01.5.2 Decide the versioning policy: SemVer, a `0.x` prerelease series starting with the first prerelease (Phase 08), and when `1.0.0` is cut. **Accept:** recorded in `project_decisions.md`.
- [ ] T01.5.3 Decide the package set and names for the later packages (generator, editor apps, CLI; the reflection package is on hold in Phase 20), even if unbuilt. **Accept:** names recorded in `project_facts.md` so later phases do not invent them.

### F01.6 Testing strategy

- [ ] T01.6.1 Define the test categories the plan uses everywhere (round trip, edit before/after, resolution, change events, platforms, plus conformance and mapping for Phases 02, 05 and 06) and the folder and naming convention for each. **Accept:** convention recorded in `project_rules.md` Testing section.
- [ ] T01.6.2 Plan the round-trip corpus: sources (the AnimationEditor's real token files if Victor shares them, Terrazzo's MIT-licensed fixtures with attribution, exports from common design tools, hand-made edge cases: CRLF, LF, mixed, tabs, 2 and 4 spaces, BOM, no trailing newline, unusual number formats such as `1e3`, `-0`, `1.50`, long `$extensions`). **Accept:** a fixture inventory with source and licence per file in `plan/phase-01-appendix/corpus-plan.md`.
- [ ] T01.6.3 Decide whether to add property-based or randomized tests (and with what library, licence-checked) for the writer's "only the affected text changes" promise. **Accept:** decision recorded; if adopted, Phase 03 owns the work.

### F01.7 AOT and trimming strategy

- [ ] T01.7.1 Specify the trimming and AOT settings: `IsAotCompatible` on `net10.0`, trim and AOT analyzers on in every build, warnings as errors, and an `IsTrimmable` assembly-metadata marker on the `netstandard2.0` asset so trimmed consumers that only see that asset still analyze it. **Accept:** settings listed; `platform-compat` has reviewed them.
- [ ] T01.7.2 Specify the AOT smoke test: a console project that loads, resolves, edits and saves a fixture, published with `PublishAot` (set in the smoke project, not passed on the command line, where it reaches the core's `netstandard2.0` restore and fails with NETSDK1207) on Windows and Linux, plus a `browser-wasm` publish smoke. **Accept:** the exact publish commands are written down for Phase 01's scaffold and the `local-test` skill.
- [ ] T01.7.3 Decide whether to enforce the "no reflection serialization" rule mechanically (for example `Microsoft.CodeAnalysis.BannedApiAnalyzers`, as Gum does, banning `JsonSerializer`, `System.Reflection.Emit` and `Type.GetType(string)` in the core). **Accept:** decision recorded.
- [ ] T01.7.4 Write down the Unity constraints for `netstandard2.0` and everything a runtime consumer references: IL2CPP compiles ahead of time and strips managed code, so no `Reflection.Emit`, no compiled expressions, no reflection over strippable members, source generators instead of reflection; `System.Text.Json` and its DLLs must ship with a Unity project (T01.4.5); no reliance on `FileSystemWatcher` (missing or unreliable on WebGL, mobile and console players; `Reload(layerIndex, stream)` is the portable path); C# language-version limits apply only to generator output (C# 9 for Unity), not to library code. **Accept:** recorded in `project_decisions.md` (Platforms and targets) and the `platform-compat` agent; the mechanical parts are in the T01.7.3 banned-API list.

### F01.8 Decision records

Write each decision with options and a recommendation, get the owner's answer, and record the result in `project_decisions.md` ("decided X, not Y, because Z").

- [x] T01.8.1 **D-01 Target frameworks.** Decided by the owner, with Victor's agreement: multi-target `netstandard2.0;net10.0` (`net8.0` dropped, since .NET 8 reached end of life on 2026-11-10); tests on `net10.0` plus the `net48` `netstandard2.0` host (T01.4.3). `netstandard2.0` exists for Unity and other older or limited runtimes. **Accept:** recorded in `project_decisions.md`, with the override of the design doc's platform requirements.
- [x] T01.8.2 **D-02 Parser model.** Decided: one `Utf8JsonReader` pass building our own node tree with byte spans for every key, value, member and comment, wrapped by our own BOM handling, UTF-8 validation, root-value check and explicit `MaxDepth`; an unedited `Save` writes the retained buffer verbatim. Rejected: `JsonDocument` plus a span side table. Two inputs the reader cannot read (a comment between a property name and its colon; a `//` comment containing U+2028 or U+2029) report `MalformedJson`, a documented exception to D-03. **Accept:** decided.
- [x] T01.8.3 **D-03 Lenient JSON.** Decided by the owner: `//` and `/* */` comments and trailing commas are accepted and preserved by default and rejected under `Strict`. A plain note member such as `"comment": "..."` (invalid DTCG: a group may hold only tokens, groups and `$` properties, spec §6.1) is kept and round-trips, and is reported as a warning naming `$description` (§5.2.1) or `$extensions` (§5.2.3) as the fix; under `Strict` it is an error. **Accept:** decided; Phase 02 and Phase 03 tests cite it.
- [x] T01.8.4 **D-04 Raw value type.** Decided: a `RawTokenValue` readonly struct over the exact UTF-8 source text (`Utf8`, `GetRawText()`, `Type`, `RawValueKind`), with `JsonElement` only through an on-demand extension, so no `System.Text.Json` type is in the core's public surface; edits are copy-on-write on the document buffer. **Accept:** decided.
- [x] T01.8.5 **D-05 Layer semantics.** Decided by the owner: follow the DTCG spec, not semantics of our own. The [Resolver Module 2025.10](https://www.designtokens.org/TR/2025.10/resolver/) defines merging: sources combine in order and the most recent occurrence wins (§6.2), the result behaves as one source (so a later layer may add paths), and aliases resolve only after the merge (§6.3), so an alias in the base follows an override in `Hard.tokens.json`. Where the spec is silent: a later layer's token replaces the earlier token whole (as the non-normative Example 16 shows), so it may change `$type`; group-level properties (`$type`, `$description`, `$deprecated`, `$extensions` on a group) set in several layers take the later layer's value per property; `$extends` applies after the merge. **Accept:** recorded in `project_decisions.md`; F02.8 pins it.
- [x] T01.8.6 **D-06 `Strict` definition.** Decided: `Strict` changes only severity, never what is parsed, kept or saved. Outside-the-spec but recoverable findings (comments and trailing commas per D-03, plain note members such as `"comment"`, `$type` values outside the spec including the non-standard `boolean` and `string`, unknown `$` members, duplicate member names) are warnings by default and errors under `Strict`; case-only name collisions are always a warning (spec 5.1 calls them valid); a UTF-8 BOM is accepted silently. **Accept:** decided; listed in the public API draft.
- [x] T01.8.7 **D-07 Duplicate keys and BOM.** Decided: duplicate member names are kept and round-trip, the last occurrence wins, each repeat is a warning (an error under `Strict`), and an edit to a duplicated path is refused with the document unchanged. A UTF-8 BOM is kept on save and never added. **Accept:** decided.
- [x] T01.8.8 **D-08 Number writing.** Decided: shortest round-trip digits in invariant culture with a JavaScript-style layout (plain digits from 1e-6 up to 1e21, otherwise `1e+21`/`1e-7`), `-0` written as `0`, NaN and infinities refused, no text change for an unchanged value, identical on every target through one internal number parser and formatter; `System.Text.Json`'s number APIs are banned in the core. `GetSingle` returns the nearest `float` and fails only outside `float`'s finite range. **Accept:** decided.
- [ ] T01.8.9 **D-09 Generator and attribute packaging.** Where the shared mapping attributes live (core package, so consumers need no extra reference for annotations) and whether the typed-accessor generator (Phase 09), the object-to-token generator (Phase 05) and the class mapper generator (Phase 06) ship as one analyzer package. Recommendation: attributes in core, one `AmberIndex.Generators` package. **Accept:** decided.
- [x] T01.8.10 **D-10 Reflection policy for Phases 05 and 06.** Decided: source generators only. Reflection-based conversion and mapping contradict the design doc's "no reflection serialization" and are on hold in Phase 20 until Victor agrees. **Accept:** decided; recorded in `project_decisions.md` (Plan governance).
- [ ] T01.8.11 **D-11 Which token editor(s).** Decided by the owner: both. The standalone Gum app (Phase 04, `gumcli` on KNI, desktop and browser) comes first and stays minimal; the design doc's Avalonia panel inside the Gum tool (Phase 11) follows; all editing logic lives once in `AmberIndex.Editor.Core` (view models, no UI dependency). Open only for Victor's part, tracked in the master-plan open question on beyond-doc work. **Accept:** decided by the owner and Victor.
- [x] T01.8.12 **D-12 Licence.** Decided: MIT, matching ShadowDusk and KernSmith. **Accept:** decided; the `LICENSE` file exists at the repo root.

### F01.9 Solution scaffold and CI build

This feature is **the solution-scaffold step** that `CLAUDE.md` and `README.md` refer to. Create the empty solution the rest of the plan builds on; no product code (design: Requirements, platform requirements).

- [x] T01.9.1 Write the failing smoke test first: one test in `tests/AmberIndex.Tests` that references the core assembly and asserts a placeholder public type exists. **Accept:** observed red before the core project exists, green after.
- [x] T01.9.2 Create `AmberIndex.slnx`, `Directory.Build.props` (single `<Version>`, nullable, warnings as errors, analyzers, deterministic), `Directory.Packages.props` (Central Package Management) and `global.json` (SDK pin, Microsoft.Testing.Platform runner). **Accept:** `dotnet build AmberIndex.slnx` is green with zero warnings.
- [x] T01.9.3 Create `src/AmberIndex/AmberIndex.csproj` with `<TargetFrameworks>netstandard2.0;net10.0</TargetFrameworks>`, `IsAotCompatible` on `net10.0`, the `System.Text.Json` reference on `netstandard2.0` only, and the packaging metadata from F01.5. **Accept:** `dotnet pack` produces a package whose dependency list is empty for `net10.0` and only `System.Text.Json` for `netstandard2.0`.
- [x] T01.9.4 Create `tests/AmberIndex.Tests` (xUnit v3, Shouldly, MTP) targeting `net10.0;net48` per T01.4.3 (the `net48` target built through the .NET Framework reference-assembly package and run on Windows). The `net48` target is added only on Windows by default (override with `-p:AmberIndexNetFrameworkHost=true|false`), so `dotnet test --solution` also works on Linux and macOS, and CI runs a separate Windows `-f net48` step that fails if the target disappears. **Accept:** `dotnet test --solution AmberIndex.slnx` runs the smoke test on `net10.0` and `net48`, and the `net48` run loads the core's `netstandard2.0` asset and System.Text.Json's `netstandard2.0` asset (both asserted in the test; the `net48` default for System.Text.Json is `lib/net462`).
- [x] T01.9.5 Create `tests/AmberIndex.AotSmoke` and document its publish command. **Accept:** `dotnet publish tests/AmberIndex.AotSmoke/AmberIndex.AotSmoke.csproj -c Release -r <rid>` succeeds with zero trim or AOT warnings on Windows and Linux (`PublishAot` is set in the smoke project; passing `-p:PublishAot=true` on the command line reaches the core's `netstandard2.0` restore and fails with NETSDK1207).
- [ ] T01.9.6 Add a CI workflow that builds and tests `net10.0` on Windows, Linux and macOS, runs the `net48` `netstandard2.0` host on Windows, and runs the AOT smoke publish. **Accept:** green on a PR; a deliberately broken test turns it red (verify the gate fails, then revert).
- [ ] T01.9.7 Update `CLAUDE.md` build commands, the `local-test` skill and `project_facts.md` to match what now exists (coordinate with whoever owns those files at the time). **Accept:** every command in those files runs as written.

## Done when

- The conformance matrix, object model, public API draft and corpus plan appendices exist and have been reviewed by the `dtcg-expert` and `platform-compat` agents.
- Every decision record D-01 to D-12 is answered by the owner and recorded in `project_decisions.md`; the Unity constraints (T01.7.4) and dependency weight (T01.4.5) are recorded.
- `dotnet build` and `dotnet test --solution AmberIndex.slnx` are green in CI on `net10.0` (Windows, Linux, macOS) and on the `net48` `netstandard2.0` host (Windows), and the AOT smoke publish is green.
- `CHANGELOG.md` `[Unreleased]` notes the scaffold; `project_facts.md` reflects the real layout and targets.

## Decisions

- Chose to put the solution scaffold in the design phase, not in Phase 02, because `CLAUDE.md` already names Phase 01 as the phase that creates the solution and Phase 02's first task is a failing test that needs a test project.

## Open questions

- None. Cross-phase questions, including Victor's review of beyond-doc work, are in [master-plan.md](master-plan.md).
