# Upstream outstanding issues

Problems AmberIndex found in projects it depends on or follows. **Nothing here has been reported upstream.** The owner decides when, and whether, each one is reported; until then an entry stays here (see `project_rules.md`, Working Style). When an issue is reported, add its upstream link to the entry; when it is fixed upstream and AmberIndex has picked up the fix, delete the entry.

Each entry: what is wrong, how it shows up, where it was found, and what AmberIndex does about it meanwhile.

## DTCG test suite

### Two negative fixtures contradict the Format Module 2025.10 text

- **Upstream:** design-tokens/community-group `test-suite/` (Format 2025.10 fixtures, vendored at commit `882ebd6716abef9a46d8ef5fb12e82009d6cee2e`).
- **Symptom:** `negative/references/json-pointer-missing-value.json` calls `{"$ref": "#/colors/color"}` (a pointer to a whole token object) invalid, but spec 6.6.2 Example 21 writes exactly that form (`"alias": { "$ref": "#/base" }`), and 7.4.6 equates `#/colors/blue` with `{colors.blue}`. `negative/references/json-pointer-space-in-path.json` says a space in a pointer must be percent-encoded, but spec 7.4.6 shows `#/brand colors/primary` with a raw space.
- **Found:** Phase 01, T01.1.2 (conformance matrix A06, A07); confirmed in Phase 02, T02.10.2 (`Conformance/FormatSuiteResolutionTests`).
- **Meanwhile:** AmberIndex follows the spec text. The first fixture is a recorded deliberate deviation (it resolves); the second still fails here, because its pointer also names a path that does not exist, so it is not a deviation in practice.

## Avalonia

### Avalonia.Browser's storage fallback never answers a cancelled open dialog

- **Upstream:** Avalonia (`Avalonia.Browser` 12.1.6), which pins the native-file-system-adapter polyfill at commit `d43ad84` for browsers without the File System Access API.
- **Symptom:** in Firefox and Safari, Avalonia's storage provider opens files through the polyfill's file input, and the polyfill never settles its promise when the dialog is cancelled, so the open waits forever. In the editor one cancelled Open would leave Open and Save dead until the page is reloaded.
- **Found:** Phase 04, T04.3.5 (`apps/AmberIndex.Editor.Web`).
- **Meanwhile:** the browser head opens files in those browsers through its own file input (`apps/AmberIndex.Editor.Web/wwwroot/files.js`), which answers a cancel through the input's `cancel` event (Firefox 91, Safari 16.4, Chrome 113 and later); Chromium keeps Avalonia's native picker.

### Avalonia.Headless.XUnit fails test discovery under xunit.v3 4

- **Upstream:** Avalonia (`Avalonia.Headless.XUnit`, every 12.x release including 12.1.6), built against xunit.v3 3.2.2.
- **Symptom:** under the repository's xunit.v3 4.0.3 a test project using it finds no tests: discovery throws a `MissingMethodException` in `TestIntrospectionHelper`.
- **Found:** Phase 04, the editor's headless UI tests (`apps/AmberIndex.Editor.Tests`).
- **Meanwhile:** the package is not referenced; the tests call Avalonia.Headless's `HeadlessUnitTestSession` directly from plain xunit.v3 facts (`apps/AmberIndex.Editor.Tests/Support/Headless.cs`), which is what its `[AvaloniaFact]` does.

## KNI and nkast.Wasm

### KNI 4.3 BlazorGL on net10.0: `nkCanvasGLContext.BufferSubData1` is not defined

- **Upstream:** nkast/Wasm (package `nkast.Wasm` 10.0.3, pulled in by `nkast.Kni.Platform.Blazor.GL` 4.3.9001).
- **Symptom:** a BlazorGL head builds and serves, then fails at startup with `Cannot read properties of undefined (reading 'bind')`. Logging shows the managed code asks for `nkCanvasGLContext.BufferSubData1`, which the package's own `CanvasGLContext.10.0.3.js` does not define. Neither the nkast/Wasm source at tag v10.0.3 nor KNI's repository contains that call, so it looks like a packaging or version mismatch.
- **Found:** Phase 04, in an early KNI BlazorGL browser head of the editor (the editor's browser head is Avalonia.Browser and uses no KNI).
- **Meanwhile:** it still blocks the KNI web sample (Phase 15, T15.3.3). A JavaScript stub for the missing function was considered and not done.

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
