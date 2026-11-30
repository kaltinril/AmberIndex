# Upstream outstanding issues

Problems AmberIndex found in projects it depends on or follows. **Nothing here has been reported upstream.** The owner decides when, and whether, each one is reported; until then an entry stays here (see `project_rules.md`, Working Style). When an issue is reported, add its upstream link to the entry; when it is fixed upstream and AmberIndex has picked up the fix, delete the entry.

Each entry: what is wrong, how it shows up, where it was found, and what AmberIndex does about it meanwhile.

## KNI and nkast.Wasm (browser head)

### KNI 4.3 BlazorGL on net10.0: `nkCanvasGLContext.BufferSubData1` is not defined

- **Upstream:** nkast/Wasm (package `nkast.Wasm` 10.0.3, pulled in by `nkast.Kni.Platform.Blazor.GL` 4.3.9001).
- **Symptom:** the BlazorGL head builds and serves, then fails at startup with `Cannot read properties of undefined (reading 'bind')`. Logging shows the managed code asks for `nkCanvasGLContext.BufferSubData1`, which the package's own `CanvasGLContext.10.0.3.js` does not define. Neither the nkast/Wasm source at tag v10.0.3 nor KNI's repository contains that call, so it looks like a packaging or version mismatch.
- **Found:** Phase 04, T04.2.4 (`apps/AmberIndex.Editor.Web`).
- **Meanwhile:** T04.2.4 stays open; the desktop head works. A JavaScript stub for the missing function was considered and not done.

### KNI 4.2 BlazorGL needs the `Module` global removed in .NET 9

- **Upstream:** nkast/Wasm 8.0.11 (KNI 4.2.9001).
- **Symptom:** `Uncaught ReferenceError: Module is not defined` at startup on net10.0; the .NET 9+ WebAssembly runtime no longer defines `Module`.
- **Found:** Phase 04, T04.2.4.
- **Meanwhile:** AmberIndex pins KNI 4.3.9001. Probably superseded by the 4.3 line; worth reporting only if 4.2 is still maintained.

## Gum and gumcli

### `gumcli edit` is documented but missing from the released tool

- **Upstream:** Gum (`GumCli` 2026.11.2.1 on NuGet).
- **Symptom:** the Gum docs describe `gumcli edit` (a JSON list of operations), but the released tool has no such command.
- **Found:** Phase 04, T04.2.2.
- **Meanwhile:** the empty `MainScreen` was written by hand and validated with `gumcli check` and `gumcli resave`.

### Generated `StandardElements.Generated.cs` uses `XmlSerializer` (not AOT-safe)

- **Upstream:** Gum codegen (`gumcli codegen` 2026.11.2.1).
- **Symptom:** the generated `RegisterFallbackStandardElements` calls `XmlSerializer`, which raises IL2026 and IL3050 under Native AOT, against Gum's own AOT guidance (JSON projects only).
- **Found:** Phase 04 AOT publish of the desktop head.
- **Meanwhile:** reported as warnings in `editor.yml`; F04.9 has to make the head AOT-clean.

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

### `//` comment containing U+2028 or U+2029 is rejected

- **Upstream:** dotnet/runtime (System.Text.Json).
- **Symptom:** the reader treats U+2028/U+2029 inside a single-line comment as an error instead of comment text.
- **Found:** the D-02 reader spike.
- **Meanwhile:** same documented exception to D-03; reported as `MalformedJson` at the comment's start.

## DTCG Format Module 2025.10 (spec text)

Ambiguities and errors in the spec itself, for the Design Tokens Community Group. Full analysis and the behavior AmberIndex adopted are in `plan/phase-01-appendix/dtcg-conformance-matrix.md`.

- **Examples are not strict JSON (A01, A02):** examples use `//` and `/* */` comments and trailing commas although section 4 says token files are JSON; Example 54 is not valid JSON; Example 12 uses the non-standard `"string"` type; some examples hold untyped values such as `"#blue"`.
- **JSON Pointer support is MAY in 6.6 but MUST elsewhere (A04).**
- **Type determination order differs between 5.2.2 and 6.7.3 (A05).**
- **The 6.4.1 `$ref` example is JSON Schema syntax**, which reads as if a group may carry `$ref`, while Examples 21 and 32 use `$ref` objects as tokens (A07; owner question 24).
- **Array references inside composite values contradict each other (A19);** the matrix recommends raising this with the group.
- **Neither the Format nor the Resolver Module says whether `$extends` applies per file or after layers merge** (owner question 25).

## Terrazzo (reference implementation behavior)

Differences from the spec that other tools reading the same files would see. Recorded for comparison; reporting them is optional.

- **Duplicate member names are handled inconsistently:** `getObjMember` returns the first match, the object-building helpers the last (D-07 draft, commit `f4418d2`).
- **Trailing commas are rejected** although the spec's own examples use them (A01).
- **Type order is the reverse of spec 5.2.2 and errors instead (A05); `$extends` accepts only the curly form (A10), merges member by member (A11) and rejects extending a descendant (A14); `{group}` with `$root` falls back to the `$root` token (A15); `$ref` fetches other files and URLs (A06).**
