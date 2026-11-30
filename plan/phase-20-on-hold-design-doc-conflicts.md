# Phase 20: On hold, design-doc conflicts

> **Status**: On Hold

**Goal:** Hold, in one visible place, every planned item that contradicts Victor's design doc, so none is built until the owner decides to lift the conflicting design-doc rule (Victor, the doc's author, may weigh in through a GitHub issue), and none is silently lost.

**Design doc:** Each item below names the section it conflicts with. Owner-approved work that is only *absent* from the design doc is not here; it stays in its phase, marked "beyond design doc; owner-approved".

**Depends on:** the owner's decision, item by item. An agreed item moves back into an active phase (with new task IDs there) and is deleted here with a one-line reason; a rejected item is deleted with a one-line reason.

## Scope

- Reflection-based (de)serialization and mapping.

### Out of scope

- Source-generator conversion and mapping (Phases 05, 06, 09): generators do not conflict with the design doc and stay active.
- Owner overrides already recorded in `project_decisions.md` that narrow or reorder the design doc (official types only, the added `net10.0` target, Victor owning the AnimationEditor's adoption). Those are decided, not held.

## Features

### F20.1 Optional reflection package for object-to-token conversion

Was F05.7. **Conflicts with:** the design doc's *Requirements*, platform requirements ("Native AOT and trimming safe: `Utf8JsonReader`/`JsonDocument`, no reflection serialization").

- [ ] T20.1.1 Write the failing tests (mapping, equivalence): for every Phase 05 generator test type, reflection output equals generator output byte for byte. **Accept:** red.
- [ ] T20.1.2 Create `src/AmberIndex.Reflection` with members annotated `[RequiresUnreferencedCode]` and `[RequiresDynamicCode]`; the core does not reference it. **Accept:** tests green; using it from the AOT smoke produces the expected warnings (documented), and the core's AOT smoke stays clean.

### F20.2 Optional reflection mapper for token-to-class mapping

Was F06.8. **Conflicts with:** the same "no reflection serialization" platform requirement.

- [ ] T20.2.1 Write the failing tests (mapping, equivalence): reflection mapping gives the same results as generated mapping for every Phase 06 generator test type. **Accept:** red.
- [ ] T20.2.2 Implement in `AmberIndex.Reflection` with `[RequiresUnreferencedCode]`/`[RequiresDynamicCode]`. **Accept:** tests green; core AOT smoke unaffected.

## Done when

- Every item is either approved by the owner and moved into an active phase, or rejected and deleted.

## Decisions

- Chose a separate package (never the core) for any reflection path, so that if the owner approves one, the core's AOT, trimming and IL2CPP promise is untouched.

## Open questions

- [ ] Owner (Victor may weigh in through a GitHub issue): may an opt-in `AmberIndex.Reflection` package exist for editor-time tooling that cannot run a source generator, given the design doc's "no reflection serialization"? Recommendation: only if a tooling consumer needs it; otherwise reject and delete this phase's items.
