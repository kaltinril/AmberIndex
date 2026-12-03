# Project Decisions

Decisions made, with the why; consult before re-litigating anything. One per line: decided X (not Y) because Z. Where a decision overrides [design-token-library.md](design-token-library.md) (Victor's original, not edited), the line says so and cites the section. Where a line points at a phase doc, the walk-through lives there.

## Identity

- Named the library **AmberIndex** (the design doc's "Library name" open question), because it fits the owner's naming style and the doc's criteria: nothing suggesting AI or crypto, no easily misspelled words.

## Scope and format

- Implement the DTCG Format Module 2025.10 and define no format of our own, because every consumer and every other DTCG tool must agree on what a file means.
- Leave content-file token references (`{Boss:Eye.Spread}` in `.achx`) to each tool, because they are each editor's convention, not DTCG.
- Write our own C# implementation, not wrap or port FnTools.DesignTokens, because it is F# and AGPL-3.0 and no maintained spec-compliant C# library exists.
- Official DTCG types only, not Terrazzo's `boolean` and `string`, because spec §8 says every token MUST use one of the spec's types. Overrides the design doc's *Requirements* item 8, the *DTCG spec coverage* "Game types" paragraph, *Prior art* and the *Open questions* line on those types.
- Resolve `number` first, then the remaining official types in a fixed order (`dimension`, `duration`, `color`, `fontWeight`, `fontFamily`, `cubicBezier`, the composites), not "on demand", because the owner wants the full set and games need these first. Overrides "Other types ... Only on demand".
- An unresolved type (non-standard or vendor) still parses, keeps its raw value, lists and round-trips, because nothing is lost by keeping raw JSON.
- Every color space the Color Module lists is read and returned as written: `GetColor` gives the token's own space and components and never converts. Conversion to sRGB is our addition, so it runs only when a consumer calls `TokenColor.TryToSrgbBytes`, and there it uses CSS Color 4 gamut mapping (OKLCh chroma reduced, clipped within a deltaEOK of 0.02), not plain clipping, which shifts hue. Owner (2026-12-01, Q29): what the spec requires stays; what we added is explicit and opt-in, never automatic.
- `boolean` and `string` are a separate non-standard extensions phase (Phase 18), as `$type` values with plain JSON values (Terrazzo's names, DTCG proposal #234), not `$extensions`, because the owner wants them eventually and the spec limits `$extensions` to metadata. Owner (2026-12-01): Phase 18 stays Future, not now; Victor is not asked about it.
- Lenient by default with a `Strict` option, because shared files carry other tools' extensions that must survive a round trip.
- Comments and trailing commas are accepted and kept by default and rejected only under `Strict` (D-03), because the spec's own examples contain them.
- Two inputs `Utf8JsonReader` cannot read (a comment between a name and its colon; a `//` comment holding U+2028 or U+2029) are `MalformedJson`, pinned and documented, not pre-processed around, because both are rare and a fix is out of proportion for v1.
- A plain note member (`"comment"`) is kept with a warning naming `$description` or `$extensions` (an error under `Strict`), because §6.1 makes it invalid while lenient reading must never lose a usable file.
- The library's own layer API in v1, not Resolver Module documents, because reading them is a design-doc non-goal (Phase 17).
- Layers merge exactly as the Resolver Module defines (D-05: later wins by path, aliases resolve after the merge), because the owner directs following the spec wherever it speaks.
- Where the Resolver Module is silent, a later token replaces the earlier whole (it may change `$type`) and group properties are later-wins per property, not Terrazzo's member merge, because Resolver Example 16 and the `$extends` rule (§6.4.3) both replace whole (A11).
- `$extends` applies after the layer merge, not per file, because the merged result behaves as one source, so a group may extend one another layer defines.
- No CSS or other platform code generation; that is Style Dictionary's job.
- Terrazzo (JavaScript, MIT) is the reference for spec behavior, not for its types, because it is the best-maintained DTCG parser and resolver.

## Diagnostics and `Strict`

- `TokenError` carries a `Severity` (`Error`, `Warning`) fixed per kind as Error, Violation (warning, error under `Strict`), StrictOnly or Advisory, in the one `Errors` list and event, never blocking resolution (an error blocks only what it names), because one list keeps a single reporting path for "a reload never throws". Beyond the design doc; owner-approved.
- `Strict` changes severity only, never what is parsed, kept or saved (D-06), per document; spec-valid but questionable input (case-only name collisions, A08) stays a warning in both modes, because `Strict` may reject only what is outside the spec and a mode that changed the bytes would break the round trip.
- Every `TokenError` path reaches its token or group (except `InvalidRootToken`'s `<group>.$root`); an object no path reaches is raw content of its parent and its findings move to the nearest addressable ancestor, because a path that does not exist, or names another valid token, misleads a consumer (phase-02-read.md, Decisions).
- A value-shape problem in a resolved type is Error-class `TypeMismatch` with no value (an alias to it gets `DependsOnBrokenToken`, A26), because spec §8 says invalid values MUST be rejected; `UnknownUnit`, `UnknownColorSpace` (raw value kept), `LegacyValueForm` (typed value used, A27), `InvalidColorHex` and an undefined composite member (`InvalidMember`, value used) are Violations, because they are recoverable (phase-10-more-value-types.md, Decisions).
- Type and reference findings belong to `TokenSet.Errors`, not `TokenDocument.Errors` (load and read problems only), because they resolve after the merge; `TokenSet.Errors` also holds each layer's load errors, so it is the one complete list (phase-02-read.md, Decisions).
- A message quotes a name, path or reference whole up to 80 characters, longer ones by their first 64 plus the length, and never quotes values, because one long name in many messages multiplies memory.
- Line and column are 1-based in UTF-16 code units, because that is how editors and .NET strings count.
- Duplicate member names are kept, last wins, each repeat a Violation naming both positions, and an edit to a duplicated path is refused (D-07, A03), because RFC 8259 makes uniqueness a SHOULD, other tools read last-wins, and edits must not guess which text to change. The same name in two layers is an override.
- A UTF-8 BOM is kept and written back, never added, and a UTF-16 or UTF-32 BOM is `MalformedJson` naming the encoding (D-07), because RFC 8259 §8.1 lets parsers ignore a BOM and the round trip must be byte-identical.

## Spec ambiguity rulings

- Every recommended ruling for A03 to A30 is adopted and recorded in [plan/done/phase-01-appendix/dtcg-conformance-matrix.md](plan/done/phase-01-appendix/dtcg-conformance-matrix.md), because each needs its spec quotes and tests beside it; the lines below repeat the ones consumers notice most.
- An untyped alias takes its target's type before the nearest group's (A05), not the group first as Terrazzo does, because §5.2.2 is the only ordered MUST covering aliases.
- An `$extends` target contributes its standalone content, so the cycle check (A14) sees every dependency; the merged size is capped (`ExtendsTooLarge`) and inherited paths are built on demand, because nested extends double per level (phase-02-read.md, Decisions).
- `$ref` resolves same-document `#/` pointers only (RFC 6901 escapes, no percent-decoding); another file, a URL or a bare `#` is an error, never fetched (A06), because inputs are streams without a base location and untrusted files must never trigger I/O.
- An object with `$ref` and no `$value` is a token whose value is the target, a `{"$ref"}` inside a `$value` stands for the target value, and a pointer to a group or metadata, or `$ref` beside `$value`, is an error (A07), because the official test suite takes that position; only an object whose one member is a string `$ref` is a reference, never merged with the target as Terrazzo does, because the spec defines no merge.
- An undefined `$` member is kept raw, never listed, a warning (error under `Strict`), while a root `$schema` is silent (A09), because other tools' files must load cleanly and every suite fixture starts with `$schema`.
- `$extends` merges by path, replacing a token or group property whole, no merging inside `$extensions` (A11), because §6.4.3 says the entire definition is replaced.
- A number keeps its text and resolves to the nearest `double`; overflow is `NumberOutOfRange`, `-0` is negative zero, extra digits round in the resolved value only (A30), because a silent `Infinity` would reach consumers as a valid number.
- The default nesting limit is 64 (an option raises it, and the typed parsers must follow), not 128, because the spec sets none, so `System.Text.Json`'s default stays (owner decision).

## Platforms and targets

- Multi-target `netstandard2.0;net10.0` (D-01), not `net8.0` as well, because .NET 8 left support on 2026-11-10 (Victor agreed); a `net8.0` consumer gets the `netstandard2.0` asset. Overrides the design doc's platform requirements.
- `netstandard2.0` is a first-class target held to the same tests (Unity on Mono and IL2CPP, other limited runtimes), not a best-effort fallback.
- Tests run on `net10.0` plus a `net48` target as the `netstandard2.0` host, not a modern process forced onto that asset, because a .NET Framework process binds the real package DLLs on a class library close to Unity's (`net48`, not `net481`: the profile Mono tracks). Overrides the design doc's *Testing*, Platforms.
- No `Reflection.Emit`, runtime code generation or reflection over strippable members in the core or anything a runtime consumer needs, because IL2CPP strips like Native AOT; the one exception is the optional `AmberIndex.Reflection` package (Plan governance).
- `System.Text.Json` stays the only `netstandard2.0` dependency, not an in-repo reader, because it is a well-tested tokenizer; D-02 and D-04 keep its types out of the public API so a reader could replace it later without a breaking change.
- (default) Pin `System.Text.Json` 10.0.15, not 11.0.0 (whose `buildTransitive` targets fail a `net8.0` or `net9.0` consumer with warnings as errors; a consumer must never need a flag for a correct build) and not 8.0.6 (out of support), with no `net8.0` target. The next pin must build clean on every framework that gets the asset; the generator's bundled copy stays 11.0.0 (compiler-only).
- Nothing in the core depends on `TokenFileWatcher`; `Reload(layerIndex, stream)` is the portable hot-reload path, because `FileSystemWatcher` is missing on the browser and some Unity players.
- Modern `LangVersion` on every target with internal polyfills, because consumers see only the DLL; generator output is limited by the consumer's compiler (C# 9 in Unity).
- Unity reach is proved by a manual smoke, not CI, because IL2CPP needs a Unity Editor and licence on the runner.
- Unity constraints (T01.7.4): High stripping with no `link.xml`; no generic virtual or interface method over a value type on a public path (IL2CPP throws; hence `GetSingle`); no threads or timers; generator output at C# 9 never referencing `System.Text.Json`; no `netstandard2.1` asset (`plan/research/netstandard2-unity.md`, section 3).
- Missing `netstandard2.0` APIs are filled in-repo, never with a polyfill package (T01.4.4): `#if !NET` copies of compiler attributes, C# 14 `extension` blocks for trivially identical members, `#if NET` only for speed-only paths with identical output, and one implementation where class libraries differ (numbers, UTF-8; D-08); ordinal comparers, a minimal `HashCode`, switch-based enum helpers (`plan/research/netstandard2-unity.md`, section 2).
- Trim and AOT settings: `IsAotCompatible` on `net10.0`, an `IsTrimmable` assembly attribute on `netstandard2.0` (the property is rejected there, NETSDK1212), warnings as errors, `TrimmerSingleWarn=false` in the smoke.
- The Native AOT smoke sets `PublishAot` in its csproj and is published per RID and run, never with `-p:PublishAot=true`, because a global property reaches the core's `netstandard2.0` restore (NETSDK1207).
- The browser-wasm smoke publishes trimmed with the whole core rooted (else the trimmer drops it) and CI checks the core is in the output; no `wasm-tools` workload; not in the `.slnx` (every build would restore the wasm pack); publish success with zero IL warnings is the bar.
- `eng/Test-PackageDependencies.ps1` reads each nuspec and fails unless the groups are exactly `net10.0` (empty) and `.NETStandard2.0` (`System.Text.Json`; `AmberIndex` alone for the reflection package), in PowerShell under `eng/`, because `pwsh` is on every runner and machine.
- Integration tests run in CI's unfiltered test step, not a filtered one, because a filter doubles them and fails on zero matches.
- Platform rules are enforced by `BannedApiAnalyzers` (`src/AmberIndex/BannedSymbols.txt`: serializers, `Reflection.Emit`, the runtime's number formatting and parsing, `Enum.GetValues`, `Environment.NewLine`, threads, timers, `Task.Run`, `FileSystemWatcher` outside the watcher) with the culture analyzers as errors, because a review can miss a call and a build cannot.

## Architecture

- One core package with no dependency beyond the base library (plus `System.Text.Json` on `netstandard2.0`); only heavy pieces (editor panel, generators) get their own packages, because the core must run in every consumer.
- Parse with one `Utf8JsonReader` pass (D-02) into our own node tree recording every byte span, and an unedited `Save` writes the retained buffer verbatim; not `JsonDocument`, which exposes no offsets, cannot keep comments and must be disposed (`plan/research/utf8jsonreader-spike.md`).
- The raw lookup returns `RawTokenValue`, a struct over the exact UTF-8 text, with no `JsonElement` in the public surface (D-04), because the slice costs nothing, matches the writer byte for byte and keeps the package replaceable; edits are copy-on-write, an alias returns its target's raw value, and change events compare raw values with whitespace and comments removed.
- `SetValue` writes a number as the shortest round-trip text in ECMAScript layout (`-0` as `0`, NaN and infinities refused, no change when unchanged) through one internal parser and formatter identical on every target (D-08), because the runtime's number code differs between targets and writes `1E+15`; the runtime is only a test oracle.
- The formatter's `Fixed128` fast path is removed (only the `BigInteger` formatter stays) while the parser's stays, because formatting runs only on edits, where its gain is invisible, and parsing runs on every reload (owner, 2026-12-01).
- Load from a `Stream` or a string, never only a path, because web builds and `TitleContainer` have no file path.
- Accessors are named after .NET runtime types (`GetSingle`, `GetDouble`, `GetInt32`), `JsonElement`'s convention; `GetBoolean` and `GetString` wait for Phase 18.
- Cached handles that update in place, plus a set-wide `Changed` event with old and new values (modelled on feature-flag SDKs), because game runtimes read every frame and must react to exactly what changed.
- Never throw during a reload but throw on a handle for a missing path, because a running game must survive a broken edit while a typo should fail at startup.
- The watcher only flags files; `ApplyPendingChanges()` does the work on the caller's thread (a flag check when idle), because game loops want events on their own thread; a deleted and recreated directory is watched again through a parent watcher, because the core starts no timer to poll (phase-13-robustness-hardening.md, T13.4).
- The core starts no thread, timer or task, and only `TokenFileWatcher` (`[UnsupportedOSPlatform]` on browser, iOS and tvOS) uses `FileSystemWatcher`, because events must fire on the caller's thread and some runtimes have no threads or file watching.
- Hot reload is the design doc's request (the AnimationEditor and FRB2 runtime rows, *Hot reload with change events*), not the spec's, and nothing watches a file unless the consumer constructs a `TokenFileWatcher`; loading takes a `Stream` or a string. Owner (2026-12-01, Q30): the watcher stays optional and parse and resolve stay on the caller's thread; moving them onto the watcher thread is dropped, and the design doc's Threading rule stands.
- New text copies its neighbours, inferred from the source bytes per insertion point (the container's members win; document styles are majority votes), never from the token tree, because the design doc says so and a file can hold a hand-edited block in another style (phase-03-write.md, Decisions).
- Rename and move are `TokenSet` edits that rewrite every alias, `$ref` and `$extends` in every layer, all layers changing or none, because edits must be atomic per call (phase-03-write.md, Decisions).
- Edits return a sealed `TokenEditResult` (`Applied`, `Error`) and a refusal leaves everything unchanged, not `bool`/`out` or exceptions, because a refusal is a content problem and a result cannot be ignored like a `bool`; not a struct, because `default` would read as refused with no error.
- A refusal carries the kind of its cause (`PathNotFound`, added for edits; `DuplicateKey`; `TypeMismatch`; the alias kinds; the reader's kinds; a load error), not a catch-all, because a consumer reacts to the cause.
- An edit is refused when it would leave any reference dangling, stop a token that resolved before from resolving, or add an error to the file, a layer document being checked against the set's merged layers, because the design doc's "a dangling alias is refused" covers every alias (phase-03-write.md, Decisions).
- New JSON text is written by an internal writer escaping only `"`, backslash and controls (`Writing/JsonText.cs`, `NewMemberText.cs`), not `Utf8JsonWriter`, because its encoders escape every non-ASCII character.
- `TokenDocument.Create()`/`Create(TokenFormatting)` gives `{}` and a line break, with `TokenFormatting` the fallback style wherever the file gives no sample, because a file created with tabs should keep writing tabs.
- Value edits were built first and structural edits with the editor, because value edits are what hot-reload tooling needed first.
- The `amberindex` tool parses its arguments by hand and writes JSON with `Utf8JsonWriter` (relaxed escaping), not an argument-binding library or a serializer, because it ships as Native AOT and a new package needs the owner (phase-12-cli-tool.md, Decisions).
- `amberindex diff` is the set's own snapshot diff (`SetLayers` from one stack to the other, read through `Changed`), not a second comparison, so the tool and a hot reload agree on what changed; because the event keeps a broken token's last good value, `diff` adds each token the second side's `Errors` newly break as an `error` entry. It exits 1 on a difference, as `diff(1)` does, so CI can gate on drift (phase-12-cli-tool.md, Decisions).
- `amberindex set`, `rename` and `move` are the library's own edits on the files as one stack (`SetRawValue` on the layer whose value wins; the set-level `TokenSet.Rename` and `Move`), never edits of the tool's own, and the tool saves through the editor's `InPlaceFileWriter` compiled in by link, restoring the files already written when one write fails, so the tool, the editor and the library agree byte for byte (phase-12-cli-tool.md, Decisions).
- `amberindex` expands `*` and `?` in a file argument's file name itself when no file has that name, case-sensitively on every OS and sorted ordinally, because PowerShell and cmd pass patterns through unexpanded (phase-12-cli-tool.md, Decisions).

## Packaging and versioning

- The public API is pinned with `PublicApiAnalyzers` (one Shipped/Unshipped pair per packable project with a public API, the core and AmberIndex.Reflection, shared by both targets, `#nullable enable`; AmberIndex.Generators exposes only its generator classes), not per-target files or a snapshot test, because a target-only member is a decision and the build catches drift first; `/release` moves Unshipped into Shipped.
- Core package metadata: description "Reads, resolves, writes and hot-reloads DTCG design token files (Format Module 2025.10), keeping every file byte-identical except for the text an edit changes."; tags `dtcg`, `design-tokens`, `tokens`, `json`, `gamedev`, `unity`, `aot`; authors and copyright from `LICENSE`; SourceLink, deterministic, a `.snupkg`; a PNG icon rendered from the SVG and a package README of its own (`src/AmberIndex/README.md`), because nuget.org renders neither relative links nor the SVG logo.
- SemVer from the single `<Version>`: a `0.x` series where a breaking change raises the minor, dotted preview labels, `1.0.0` when the v1 scope is complete and a consumer has adopted a package; not `1.0.0` first or calendar versions, because the API is a draft until used.
- Every later package and project is `AmberIndex.<Area>` (`project_facts.md`), the CLI command `amberindex`, so they sort together and no phase invents a name.
- The typed-accessor generator reads token files with the core's own code, never a second reader (owner: no duplicated code); its Roslyn 3.8 Unity build compiles the core's sources against the `System.Text.Json` 6.0.0-preview Unity provides, because Unity accepts only that version in generators (phase-09, Decisions).
- (default) Generator diagnostic IDs share one `AMB` range by block (AMB0001 to 0499 core `TokenErrorKind`s, one per kind as `(int)kind + 1`, 42 used; AMB0501 to 0599 object to token; AMB0601 to 0699 token to class; AMB1001 to 1999 typed accessors), so an ID's origin stays readable.
- The mapping attributes live in the core (`AmberIndex.Mapping`, no runtime behavior) and the three generators ship in one package, `AmberIndex.Generators` (D-09), because consumers need no extra reference and one package means one Roslyn choice and one copy of the rules. Beyond the design doc; owner-approved.
- Generated mappers read through `TokenScope` and `TokenMappingCollector` (ordinal members in a `TokenMappingShape`), not dot-path reads, because populating then builds no strings, a full match allocates nothing, and the rules live once in the core.
- A C# `required` member is a required token in both mapping routes, the generator and `AmberIndex.Reflection`: a missing token is a `MissingRequired` error in `Create` and `Populate` alike, and `Create` leaves the member at its default. Decided 2026-12-01 with the required-member fix.
- The public API carries nothing before `0.1.0` final that neither the spec nor the design doc needs: the `(TokenPath)` overloads that only forwarded `.Text` are removed and the `TokenScope` members nothing outside the core assembly used are internal, because a preview consumer must never come to depend on them (owner, 2026-12-01, Q31). A shipped member that goes gets a `*REMOVED*` line in `PublicAPI.Unshipped.txt`, never an edit to the Shipped file.

## Testing

- Seeded randomized tests with an in-repo SplitMix64, not FsCheck or CsCheck and not `System.Random`, because a fixed seed list already reproduces failures, a library is another licence, and `System.Random` is not stable across .NET versions.
- Mutation tests bound work by counting allocated bytes per case on `net10.0` (a linear budget) plus a single-shot 30-second wall-clock guard that fails the case with its time, not timing alone or an operation counter, because timing is flaky on CI and counters need hooks in the core; `net48` has only the guard.
- The long mutation run is optional and on demand at about 20000 cases, not a `/release` step at a million, because the owner judged a 50-minute run per release overkill.
- Every mutated input is compared against an independent route, not only "does not throw", because a parser that silently returns a wrong value is as much a bug as a crash.
- The independent review is one agent review per release on the release PR, not one per PR, because one review of everything since the last release still gates every published package.
- The benchmark allocation gate (allocated bytes per operation against `benchmarks/regression-baseline.json`) stays a release step, and the `--job short` time-ratio gate (1.5x) is dropped, because timings on a shared runner are too noisy for a gate and allocations are deterministic (owner, 2026-12-01).
- The Unity smoke is not a release step until it has run once, because Unity 2022.3.5f1 is installed but the Hub is not logged in, so it cannot run; the step returns once it has run once, and what blocks it is in `project_facts.md`, Unity (owner, 2026-12-01).
- Third-party fixtures are copied from `git archive` of a pinned commit in a bare clone with `core.autocrlf=false` and checked against blob hashes, not from a checkout, because a Windows checkout rewrites line endings; each vendored folder's `README.md` records source, commit and licence.
- One `sha256sum` manifest guards every non-vendored fixture, not per-test constants (new fixtures would go unguarded); the recording script adds new fixtures only and refuses changes without `-AcceptChanges`, so a line-ending conversion cannot be silenced by the step meant to record new files.

## Migration and consumers

- Every consumer references AmberIndex as a NuGet package, not copied source or a submodule, because a package version lets each repo choose when it takes a change.
- Victor owns the AnimationEditor's adoption; this plan did no switch-over work and its first milestone was the first prerelease plus a consumer spike. Overrides the design doc's *Migration*; the doc's list of what stays in the AnimationEditor remains his guide.

## Plan governance

- Victor reviews owner-approved work after the fact by opening GitHub issues, never through a sign-off anything waits for, because the owner directed it.
- Work that contradicts the design doc goes On Hold until the owner lifts the rule; work merely absent from the doc stays in its phase marked "beyond design doc; owner-approved", because only the owner changes scope.
- The owner's 2026-11-30 directive that agents review and decide everything and the owner reviews nothing was temporary, for the first preview, and is retracted (2026-12-01). What was adopted under it stands until the owner reverses it, and questions the spec and the design doc leave open go to the owner again.
- Reflection-based conversion and mapping ships as the separate, optional `AmberIndex.Reflection` package (Phase 20), never in the core, overriding the design doc's "no reflection serialization" for that package only, because tooling that cannot run a generator gets a path while the core stays AOT and IL2CPP safe. It must give the same bytes and results as the generators by sharing their mapping rules; a divergence is a bug (owner, 2026-12-01).
- Its API is one instance class, `TokenReflectionContext`, mirroring a generated context and going through the core's shared mapping surface, because a context caches per-type analysis and the shared rules guarantee equal output; a rejected type throws `InvalidOperationException` naming the generator's `AMB` IDs.
- It takes members in metadata declaration order (a property with no backing field just before the next auto property), a documented difference from the generator for a public field declared between; (default) no `[TokenOrder]` until a consumer needs it, and no PDB sequence points.
- The standalone editor was built small first (Phase 04) with every advanced feature in Phase 19, because the owner wants to start simple; both editors exist (D-11), the Gum app and then the design doc's Avalonia panel (Phase 11), over one shared `AmberIndex.Editor.Core`.
- The editor core shows the file through one live `TokenSet` rebuilt from its events and treats applying the shown value as a no-op by value, so an alias is never replaced by its target (phase-04-editor-ui-gum.md, Decisions).
- The editor core may hold internal file-system helpers (`InPlaceFileWriter`, through `InternalsVisibleTo`) but no UI code, because safe saving is editing logic both editors need.
- The desktop editor opens files with the OS's own dialog through per-OS code, not a dialog package, so it takes no new package, and prompts about unsaved changes on its in-app Open and Close, because KNI cannot cancel a window close.
- The editor saves in place with a hidden backup (`InPlaceFileWriter`), not by writing a sibling and moving it over, because the move drops ACLs, owner, mode and hard links and turns a symbolic link into a plain file (phase-04-editor-ui-gum.md, Decisions).
- The editor's New is the document `TokenDocument.Create()` returns, named `untitled.tokens.json` until its first save, and Save on it asks where (Save As), not a format of the editor's own, so a new file is exactly what the library writes; the editor core runs one file command at a time, because the system dialogs leave the window live and the file-system head saves into the file it last opened or saved as (phase-21-finish-the-editor.md, Decisions).
- The editor's add, delete and rename are controls in the details pane that act on the selection (add into the selected group, `AddParent`) and go through `AddToken`, `AddGroup`, `Delete` and `TokenSet.Rename` only, rebuilding the tree after each since an empty group's add or delete raises no set event; a delete asks nothing, because the file changes only on Save (phase-21-finish-the-editor.md, Decisions).
- The editor's look stays inside the Dark Pro theme: one spacing scale (4, 8, 16), three type sizes (12 px titles and secondary text, the theme's 14 px body), the theme's own focus, hover and selection, and the editor's error red for refused edits, so a theme update restyles the editor without a second palette to keep in step (phase-21-finish-the-editor.md, Decisions).

## Process and infrastructure

- MIT licence, a single `<Version>` in `Directory.Build.props` and Central Package Management, matching the owner's sibling libraries, so every consumer may use the package and versions cannot desync.
- xUnit v3 in Microsoft.Testing.Platform mode, not VSTest (retired; xunit.v3 dropped it on the .NET 10 SDK); Shouldly, with FluentAssertions banned (8.x needs a paid licence); no paid, non-commercial-only or split-licence dependency anywhere.
- `https://github.com/kaltinril/AmberIndex` is the permanent repository URL for metadata, SourceLink and Trusted Publishing, because the owner confirmed it.
- Publish to nuget.org with Trusted Publishing (`NuGet/login`), not a stored API key, because nuget.org caps keys at 30 days.
- (default) The release workflow is `workflow_dispatch` with a `version` input, run by the owner on `main` after the release PR merges, failing unless the input equals `<Version>`; the first preview published all three packages together.
- CI policy (owner, 2026-12-01): the full matrix runs only on pull requests into `main` and pushes to `main`; a pull request into `develop` gets one light ubuntu job (restore, build, `dotnet test --solution`); nothing runs on a plain push to `develop`. Feature branches PR into `develop` and `develop` PRs into `main`, because the full matrix per feature is CI time the project does not need, while `develop` still gets one green build per merge.

## Accepted by default (2026-11-30)

- The owner delegated the questions below to the recorded recommendations on 2026-11-30; each stands until the owner reverses it. An entry tagged **(default)** here or elsewhere in this file, or a plan question marked "Accepted by default 2026-11-30", is such a recommendation; one tagged **(default, coordinator)** had no recorded recommendation and was decided by the session under the same delegation. The owner's intentional decisions carry no tag.
- (default) The writer may edit `$type` and `$deprecated` (`SetType`, `SetDeprecated`).
- (default) A comment on the lines directly above a member belongs to it and goes with it when deleted or moved.
- (default) A move into a group whose `$type` would retype the moved token, or any token aliasing it, is refused.
- (default) Matrix A22 (`$value: null` is `TypeMismatch`) applies to official types only; a `null` on another type stays raw.
- (default) The loader's defaults are 16 MB of input and alias chains of 1,024 links, each with an option to raise it.
- (default) Findings build their path on demand; there is no name-length limit.
- (default) `TokenFileWatcher` does not follow links (any reparse point, cloud placeholders included), checked when flagged and again when opened.
- (default) A read-only accessor exposes a token's `$value` as written (`TokenInfo.WrittenValue`), for the editor.
- (default) The public API draft's section 7 items stand as built, `TokenFormatting` and `PathNotFound` included.
- (default) Phase 02's layer questions stand as built: severity follows the layer whose text a finding quotes; a token and a group at one path, the later replaces the earlier whole; `$extends` set in several layers, the latest wins; merged listing order is the first layer's order, then added paths.
- (default) A typed value whose `{"$ref"}` substitution passes the copy limit stays `TypeMismatch`.
- (default) Colors: every Color Module space is parsed and `TryToSrgbBytes` stays as shipped; 3- and 4-digit legacy hex strings are read with a warning (A27); spaces outside the Color Module are `UnknownColorSpace` and raw, with no `xyz` alias; `cubicBezier` gets a small easing helper.
- (default) Phase 18 is opt-in; Phase 17 stays deferred.
- (default) Generators and mapping: accessors are handles, from the base file only; collections unsupported in v1 except DTCG arrays; enums default to `number`; `$type` on every generated token; exact case-sensitive matching with a naming policy opt-in; a member may bind to a handle; `AmberIndex.Reflection` targets the core's frameworks.
- (default) Editor: the web build is hosted beside the docs; no `dotnet tool`; own open-dialog interop per OS; the in-app close prompts, with an upstream request to KNI for a cancellable exit; the Gum tool panel matches the Gum tool's Avalonia major version; Phase 19 starts with undo and redo, then search, then structural editing.
- (default) Docs and prereleases go to GitHub Pages and nuget.org; the first spike lives in `samples/`; ShadowDusk's need is decided after F08.5's note; `handle.Value` is a field read plus a volatile load.
- (default, coordinator) The editor's tree view stays in this repo (a flattened row list in a Gum `ListBox`); a Gum `TreeView` is offered upstream later.
- (default, coordinator) Editor fonts: the Dark Pro theme's runtime fonts, rasterized by KernSmith's FreeType backend registered at startup (the theme itself is the owner's own approval).
- (default, coordinator) `TokenFileWatcher` alone uses `FileSystemWatcher`, under one scoped `#pragma warning disable RS0030`.
- (default, coordinator) The per-read baseline is the measured one: a path read costs about 49 ns, 4.7 times a dictionary lookup, instead of the 2x suggested, because a handle is the per-frame path.
- (default, coordinator) Phase 08's consumer spikes in other repos are done by an agent in local scratch clones and never pushed.
- (default, coordinator) A token that holds children (`ValueAndChildren`) takes its type from its own `$type`, else the nearest group's, never from an alias in its `$value`; the mutation tests' reference resolver follows it.
