# Upstream outstanding issues

Problems AmberIndex found in projects it depends on or follows. **Nothing here has been reported upstream.** The owner decides when, and whether, each one is reported; until then an entry stays here (see `project_rules.md`, Working Style). When an issue is reported, add its upstream link to the entry; when it is fixed upstream and AmberIndex has picked up the fix, delete the entry.

Each entry: what is wrong, how it shows up, where it was found, and what AmberIndex does about it meanwhile.

## DTCG test suite

### Two negative fixtures contradict the Format Module 2025.10 text

- **Upstream:** design-tokens/community-group `test-suite/` (Format 2025.10 fixtures, vendored at commit `882ebd6716abef9a46d8ef5fb12e82009d6cee2e`).
- **Symptom:** `negative/references/json-pointer-missing-value.json` calls `{"$ref": "#/colors/color"}` (a pointer to a whole token object) invalid, but spec 6.6.2 Example 21 writes exactly that form (`"alias": { "$ref": "#/base" }`), and 7.4.6 equates `#/colors/blue` with `{colors.blue}`. `negative/references/json-pointer-space-in-path.json` says a space in a pointer must be percent-encoded, but spec 7.4.6 shows `#/brand colors/primary` with a raw space.
- **Found:** Phase 01, T01.1.2 (conformance matrix A06, A07); confirmed in Phase 02, T02.10.2 (`Conformance/FormatSuiteResolutionTests`).
- **Meanwhile:** AmberIndex follows the spec text. The first fixture is a recorded deliberate deviation (it resolves); the second still fails here, because its pointer also names a path that does not exist, so it is not a deviation in practice.

## KNI and nkast.Wasm

### KNI 4.3 BlazorGL on net10.0: `nkCanvasGLContext.BufferSubData1` is not defined

- **Upstream:** nkast/Wasm (package `nkast.Wasm` 10.0.3, pulled in by `nkast.Kni.Platform.Blazor.GL` 4.3.9001).
- **Symptom:** the BlazorGL head builds and serves, then fails at startup with `Cannot read properties of undefined (reading 'bind')`. Logging shows the managed code asks for `nkCanvasGLContext.BufferSubData1`, which the package's own `CanvasGLContext.10.0.3.js` does not define. Neither the nkast/Wasm source at tag v10.0.3 nor KNI's repository contains that call, so it looks like a packaging or version mismatch.
- **Found:** Phase 04, T04.2.4 (`apps/AmberIndex.Editor.Web`).
- **Meanwhile:** T04.2.4 stays open; the desktop head works. A JavaScript stub for the missing function was considered and not done.

### KNI's `Game.Exiting` cannot be cancelled

- **Upstream:** KNI (`Xna.Framework.Game`, `Game.Exiting` and `OnExiting(EventArgs)` in the source on its main branch).
- **Symptom:** a game cannot refuse to close, so an editor built on KNI cannot ask about unsaved changes when its window is closed; MonoGame 3.8.1 added `ExitingEventArgs.Cancel` for this.
- **Found:** Phase 04, T04.7.1.
- **Request:** a cancellable exit, as MonoGame's `ExitingEventArgs.Cancel`, so a game can ask before its window closes. To be reported by the owner (phase-04 Open questions, accepted recommendation).
- **Meanwhile:** the desktop editor asks about unsaved changes on its own Open and Close actions and marks them in its file line; closing the window discards them.

### KNI 4.2 BlazorGL needs the `Module` global removed in .NET 9

- **Upstream:** nkast/Wasm 8.0.11 (KNI 4.2.9001).
- **Symptom:** `Uncaught ReferenceError: Module is not defined` at startup on net10.0; the .NET 9+ WebAssembly runtime no longer defines `Module`.
- **Found:** Phase 04, T04.2.4.
- **Meanwhile:** AmberIndex pins KNI 4.3.9001. Probably superseded by the 4.3 line; worth reporting only if 4.2 is still maintained.

### KNI content readers carry trim and AOT warnings

- **Upstream:** KNI (`nkast.Xna.Framework.Content` 4.3.9001; desktop head).
- **Symptom:** under Native AOT the reflection-based `.xnb` readers raise IL3050 (`MultiArrayReader<T>.Read`), IL2057 (`ContentTypeReaderManager.ResolveReaderType`, `Type.GetType(string)`), IL2087 (`ReflectiveReader<T>.Read`) and IL2070 (`ContentExtensions.GetAllFields`, `GetAllProperties`, `GetDefaultConstructor`); collapsed (the default), IL2104 and IL3053 for `Xna.Framework.Content`.
- **Found:** Phase 04, F04.9 (desktop head AOT publish).
- **Meanwhile:** the editor ships no `.xnb` files; Gum loads its `.png` textures with `Texture2D.FromStream` and asks the `ContentManager` only for a missing texture, which then finds no `.xnb` either. Listed in `apps/aot-known-warnings.txt`, like the Gum entry "`Gum.KNI` carries trim warnings under Native AOT".

## Gum and gumcli

### `gumcli edit` is documented but missing from the released tool

- **Upstream:** Gum (`GumCli` 2026.11.2.1 on NuGet).
- **Symptom:** the Gum docs describe `gumcli edit` (a JSON list of operations), but the released tool has no such command.
- **Found:** Phase 04, T04.2.2.
- **Meanwhile:** the empty `MainScreen` was written by hand and validated with `gumcli check` and `gumcli resave`.

### Generated `StandardElements.Generated.cs` uses `XmlSerializer` (not AOT-safe)

- **Upstream:** Gum codegen (`gumcli codegen` 2026.11.2.1; still unconditional in Gum's source on 2026-11-22).
- **Symptom:** the generated `RegisterFallbackStandardElements` (a module initializer) calls `XmlSerializer`, which raises IL2026 and IL3050 under Native AOT, against Gum's own AOT guidance (JSON projects only). Codegen writes the file on every whole-project run with no option to skip it, even for a game that loads a `.gumj` and never needs the fallback.
- **Found:** Phase 04 AOT publish of the desktop head.
- **Meanwhile:** F04.9 keeps the generated file committed but excludes it from compilation (`<Compile Remove>` in `apps/AmberIndex.Editor/AmberIndex.Editor.csproj`, explained in `apps/README.md`); the editor loads its `.gumj`, so nothing used the fallback.

### `Gum.KNI` carries trim warnings under Native AOT

- **Upstream:** Gum (`GumCommon` and `KniGum` in `Gum.KNI` 2026.11.2.1 and 2026.11.30.1-preview.14, and the `CsvHelper` 33.1.0 and `BrotliSharpLib` 0.3.3 packages they pull in). The preview adds IL2026 and IL2075 in Forms' binding machinery (`BinderHelpers`, `NpcBindingExpression`), which resolves view-model members by name; the editor sets no binding.
- **Symptom:** a Native AOT publish with `TrimmerSingleWarn=false` reports IL2067 in `ElementSaveExtensions.TryCreateStrongTypeForElement`, whose `UnconditionalSuppressMessage` names IL2072 instead (its justification holds: every registered `Type` comes through `RegisterGueInstantiationType`, annotated `PublicConstructors`); IL2070 in `BehaviorFormsPropertyApplier.TrySet`, whose `Type formsType` parameter lacks the `PublicProperties` annotation its callers' `formsControl.GetType()` carries; four IL2070 in CsvHelper's record-mapping reflection, reachable from the CSV localization loader, which only reads cells as strings; IL2091 in `BrotliSharpLib.Brotli.CreateStruct<T>`, reachable from the `.gumpkg` bundle reader. Collapsed (the default), they show as IL2104 for `GumCommon`, `KniGum`, `CsvHelper` and `BrotliSharpLib`.
- **Found:** Phase 04, F04.9 (desktop head AOT publish).
- **Meanwhile:** none affects the editor (no localization files, no bundle, codegen registers factories rather than types). They are listed with these reasons in `apps/aot-known-warnings.txt`, which `apps/aot-warning-gate.sh` lets through while still printing them; there is no documented way to suppress one warning inside another assembly. T04.9.2 (zero warnings) waits on this entry and the KNI content entry.

### KernSmith's Gum font generator discovers rasterizers by reflection

- **Upstream:** KernSmith (`KernSmith.GumCommon` 2026.11.30.1-preview.14, through `Gum.Themes.DarkPro.Kni`).
- **Symptom:** under Native AOT the generator's static constructor finds rasterizer backends by type name (IL2059), which trimming removes, so every runtime font fails with "Rasterizer backend 'FreeType' is not registered" and text falls back to the default font, icon glyphs to '?'. A theme consumer cannot tell from the theme's README that a registration is needed.
- **Found:** Phase 04, the Dark Pro theme in the desktop head's AOT binary (off-screen snapshot).
- **Meanwhile:** `EditorGame` registers `FreeTypeRasterizer` before `DarkProTheme.Apply()`, as KernSmith's README documents for Native AOT; the warning is listed in `apps/aot-known-warnings.txt`. A theme (or Gum) registering its backend itself would make this automatic.

### KNI buffers reflect over vertex and index types

- **Upstream:** KNI (`nkast.Xna.Framework.Graphics` 4.3.9001), reached through `Apos.Shapes.KNI` 0.10.1 (`Gum.Shapes.KNI`).
- **Symptom:** a Native AOT publish reports IL2067 in `VertexDeclaration.FromType(Type)` and IL3050 in `IndexBuffer.SizeForType(GraphicsDevice, Type)`: both take a `Type` without the annotations their reflection needs.
- **Found:** Phase 04, the Dark Pro theme's shapes in the desktop head's AOT publish.
- **Meanwhile:** Apos.Shapes passes its own vertex struct, referenced directly, and the AOT binary draws the shapes; listed in `apps/aot-known-warnings.txt`.

### `gumcli new --platform kni` scaffolds an out-of-support target

- **Upstream:** Gum (`Templates/Platforms/Kni/Host.csproj.template`).
- **Symptom:** the KNI template targets `net8.0` (out of support since 2026-11-10) and pins KNI 4.2.9001, which cannot run its browser head on .NET 9 or later. It also writes inline package versions, which fail under Central Package Management.
- **Found:** Phase 04, T04.2.2.
- **Meanwhile:** the scaffold was generated in a scratch folder, moved into `apps/`, retargeted to `net10.0` and KNI 4.3.9001, with versions in `apps/Directory.Packages.props`.

### `Gum.KNI` 2026.11.2.1 is built against KNI 4.2 while Gum's source uses 4.3

- **Upstream:** Gum (NuGet `Gum.KNI`).
- **Symptom:** a version mismatch rather than a confirmed bug; the empty screen runs on KNI 4.3, but untested Gum paths may hit binary differences.
- **Found:** Phase 04, T04.2.5.
- **Meanwhile:** watch for failures from F04.3 onward.

### `ProjectCodeSettings.codsj` stores `CodeProjectRoot` with Windows backslashes

- **Upstream:** Gum codegen settings.
- **Symptom:** codegen settings written on Windows contain backslash paths; regenerating on Linux or macOS is untested and may fail.
- **Found:** Phase 04, T04.2.3.
- **Meanwhile:** generated code is committed, so a clean clone on any OS builds without regenerating.

## System.Text.Json (`Utf8JsonReader`)

### Comment between a property name and its colon is rejected

- **Upstream:** dotnet/runtime (System.Text.Json; same on 8.0.34, 10.0.15 and the 11.0.0 package on every asset).
- **Symptom:** with `JsonCommentHandling.Allow`, `{"a" /*c*/ : 1}` is a reader error, while comments are accepted everywhere else between tokens.
- **Found:** the D-02 reader spike (`plan/research/utf8jsonreader-spike.md`).
- **Meanwhile:** a documented exception to D-03; such a file reports `MalformedJson`, pinned by a test.

### With comments allowed, a comment can stand in for a missing comma or value

- **Upstream:** dotnet/runtime (System.Text.Json `Utf8JsonReader`, `JsonCommentHandling.Allow`; same on net10.0 and the 11.0.0 package on net48).
- **Symptom:** `{"a": 1 /* c */ "b": 2}`, `{"a": [1 /* c */ 2]}`, `{"a": /* c */ }` and `{"a": /* c */ , "b": 1}` read without error when comments are allowed as tokens, while the same text is rejected with `JsonCommentHandling.Skip` (and by `JsonDocument`). The reader's comma and value checks appear not to run across a comment token.
- **Found:** the loader mutation tests (T13.3.1, `LoaderMutationTests.Comment_in_place_of_a_comma_or_a_value_is_MalformedJson`).
- **Meanwhile:** AmberIndex works around it: after a comment, `DocumentReader` checks the gap to the next token itself (after a value inside a container, a comma before anything but the closing bracket; after a name, a value with no comma before it) and reports `MalformedJson` at the token that is wrong. `LoaderMutationTests` pins these shapes and their valid neighbours.

### `//` comment containing U+2028 or U+2029 is rejected

- **Upstream:** dotnet/runtime (System.Text.Json).
- **Symptom:** the reader treats U+2028/U+2029 inside a single-line comment as an error instead of comment text.
- **Found:** the D-02 reader spike.
- **Meanwhile:** same documented exception to D-03; reported as `MalformedJson` at the comment's start.

## DTCG Format Module 2025.10 (spec text)

Ambiguities and errors in the spec itself, for the Design Tokens Community Group. Full analysis and the behavior AmberIndex adopted are in `plan/done/phase-01-appendix/dtcg-conformance-matrix.md`.

- **Examples are not strict JSON (A01, A02):** examples use `//` and `/* */` comments and trailing commas although section 4 says token files are JSON; Example 54 is not valid JSON; Example 12 uses the non-standard `"string"` type; some examples hold untyped values such as `"#blue"`.
- **JSON Pointer support is MAY in 6.6 but MUST elsewhere (A04).**
- **Type determination order differs between 5.2.2 and 6.7.3 (A05).**
- **The 6.4.1 `$ref` example is JSON Schema syntax**, which reads as if a group may carry `$ref`, while Examples 21 and 32 use `$ref` objects as tokens (A07; owner question 24).
- **Example 57 contradicts 9.1's array aliasing (A19), not yet reported:** 9.1 says a reference in a composite array resolves "to a single value ..., never to arrays themselves" and that a referenced array "is treated as a single element", and 9.7 allows only array values for `gradient`, yet Example 57 uses `"{gradient.start-stop}"`, a gradient token whose value is a one-stop array, as one stop. AmberIndex reads a one-item array target as its item (matrix A19); the group should say which reading is meant.
- **Neither the Format nor the Resolver Module says whether `$extends` applies per file or after layers merge** (owner question 25).

## DTCG Color Module 2025.10 (spec text)

### XYZ components are limited to [0, 1], which excludes the D65 white point

- **Upstream:** DTCG Color Module 2025.10, sections 4.2.13.1 (`xyz-d65`) and 4.2.14.1 (`xyz-d50`): "X: A number between 0 and 1", and the same for Y and Z.
- **Symptom:** standard XYZ values go above 1. The D65 white point is about (0.9505, 1, 1.0888), so white cannot be written in `xyz-d65`, and bright wide-gamut colors exceed 1 in both XYZ spaces. CSS Color 4 sets no upper bound on XYZ.
- **Found:** Phase 10, F10.3 (color parser).
- **Meanwhile:** AmberIndex follows the text and rejects XYZ components outside [0, 1] (`OutOfRange`), pinned by a test in `ColorValueTests`. If the group changes the range, the check goes with it.

## Terrazzo (reference implementation behavior)

Differences from the spec that other tools reading the same files would see. Recorded for comparison; reporting them is optional.

- **Duplicate member names are handled inconsistently:** `getObjMember` returns the first match, the object-building helpers the last (D-07 draft, commit `f4418d2`).
- **Trailing commas are rejected** although the spec's own examples use them (A01).
- **Type order is the reverse of spec 5.2.2 and errors instead (A05); `$extends` accepts only the curly form (A10), merges member by member (A11) and rejects extending a descendant (A14); `{group}` with `$root` falls back to the `$root` token (A15); `$ref` fetches other files and URLs (A06).**
