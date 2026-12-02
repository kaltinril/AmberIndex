# Phase 20: Optional reflection package

> **Status**: Complete

**Goal:** A consumer that cannot run a source generator (for example editor-time tooling) can convert objects to tokens and map tokens to classes through a separate, optional, opt-in NuGet package, `AmberIndex.Reflection`, while the core `AmberIndex` package and everything a runtime consumer needs stay reflection-free and Native AOT, trimming and IL2CPP safe.

**Design doc:** Overrides the platform requirement "Native AOT and trimming safe: `Utf8JsonReader`/`JsonDocument`, no reflection serialization" (*Requirements*, platform requirements) for this one package only, by owner decision (`project_decisions.md`, Plan governance); the core still meets it. Builds on the object-to-token conversion (Phase 05) and token-to-class mapping (Phase 06) that the owner approved beyond the design doc.

**Depends on:** Phase 05 (mapping rules, attributes and generated writers to compare against) for F20.1; Phase 06 (generated mapping to compare against) for F20.2.

**Can run in parallel with:** any phase that does not edit Phase 05 and 06's shared mapping rules, once the generator it is compared against exists; it touches only its own project.

## Scope

- A separate NuGet package, `AmberIndex.Reflection` (`src/AmberIndex.Reflection/`), that references the core; the core never references it.
- Reflection-based object-to-token conversion (carried over from the old F05.7) and token-to-class mapping (carried over from the old F06.8), following the same mapping rules and attributes as the Phase 05 and 06 generators and giving the same results.
- Every public entry point annotated `[RequiresUnreferencedCode]` and `[RequiresDynamicCode]`, so a trimming or Native AOT consumer gets a build warning.
- Documented as opt-in and not for Native AOT or Unity IL2CPP; the source generators (Phases 05 and 06) stay the recommended path.

### Out of scope

- Any reflection in the core or in anything a runtime consumer needs (`project_decisions.md`, Platforms and targets).
- Mapping rules or attributes of its own: the package reuses Phase 05 and 06's, so the two routes never disagree.

## Features

### F20.1 Reflection-based object-to-token conversion

- [x] T20.1.1 Write the failing tests (mapping, equivalence): for every Phase 05 generator test type, reflection output equals generator output byte for byte. **Accept:** red.
- [x] T20.1.2 Create `src/AmberIndex.Reflection` with members annotated `[RequiresUnreferencedCode]` and `[RequiresDynamicCode]`; the core does not reference it. **Accept:** tests green; using it from the AOT smoke produces the expected warnings (documented), and the core's AOT smoke stays clean.

### F20.2 Reflection-based token-to-class mapping

- [x] T20.2.1 Write the failing tests (mapping, equivalence): reflection mapping gives the same results as generated mapping for every Phase 06 generator test type. **Accept:** red.
- [x] T20.2.2 Implement in `AmberIndex.Reflection` with `[RequiresUnreferencedCode]`/`[RequiresDynamicCode]`. **Accept:** tests green; core AOT smoke unaffected.

### F20.3 Packaging and documentation

- [x] T20.3.1 Pack `AmberIndex.Reflection` with a package README and XML docs that say it is opt-in, not for Native AOT or Unity IL2CPP, and that the Phase 05 and 06 generators are the recommended path; its only package dependency is the core. **Accept:** the README and API docs say so; the package dependency check covers it.

## Done when

- Both reflection routes give the same results as the generators on every generator test type, on every test target.
- The core's AOT and browser-wasm smokes stay clean, and the core references nothing in `AmberIndex.Reflection`.
- `CHANGELOG.md` `[Unreleased]`, the package README and the docs site say the package is opt-in and not for Native AOT or IL2CPP.

## Decisions

- Chose a separate package (never the core) for any reflection path, so the core's AOT, trimming and IL2CPP promise is untouched.
- The API is one `TokenReflectionContext` whose generic methods mirror a generated context's, with settings from its constructor or a context class's attributes (`FromAttributes`); it writes through `TokenDocumentBuilder` and `UpdateFrom` and reads through `TokenScope` and `TokenMappingCollector` (`project_decisions.md`, Plan governance).
- Equivalence is tested in `tests/AmberIndex.Reflection.Tests` on `net10.0` and `net48`, against the generated code for mirrors of every Phase 05 and 06 generator test type that compiles (the compile-time-only file checks, F06.6 `File`/`BasePath`, have no run-time counterpart), plus a seeded hostile-input test with the generated mapper as the oracle.
- Member order comes from metadata; a property with no backing field cannot be placed against a public field declared after it, which is documented with its fix rather than guessed (`project_decisions.md`, Plan governance).
- T20.1.2's warnings were checked with a scratch `IsAotCompatible` consumer on both assets (IL2026 and IL3050 at the constructor and at `ToDocument`); `PackageTests` keeps every public entry point annotated, and the AOT smoke does not reference the package, so the core's smoke is unchanged.

## Open questions

- [x] Should the shared mapping attributes gain an explicit member order (for example `[TokenOrder(n)]`), so the reflection route can match the generator for a public field declared after a computed property? Recommendation: no until a consumer hits it; the documented fix (declare the field first, or use auto properties) covers it. Accepted by default 2026-11-30 (the session's recommendation; revisable): no `[TokenOrder]` until a consumer hits it.
- [x] Target frameworks of `AmberIndex.Reflection`? Recommendation: the core's (`netstandard2.0;net10.0`), so editor tooling on either can use it. Accepted by default 2026-11-30 (owner bulk-accepted the recorded recommendation; not a deliberate owner decision; revisit freely): the core's (`netstandard2.0;net10.0`).
