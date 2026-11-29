# Phase 17: DTCG Resolver Module and spec-version tracking

> **Status**: Future

**Goal:** AmberIndex reads DTCG Resolver Module documents (sets, modifiers, `resolutionOrder`) into its override layers, and tracks later Format Module revisions, without breaking files or consumers written against 2025.10.

**Design doc:** Non-goals ("The DTCG Resolver Module format in v1. Override layers use the library's own API until that spec is stable"); Open questions ("When to adopt the DTCG Resolver Module format for override layers").

**Relation to Phase 02 (reconciled):** the [Resolver Module 2025.10](https://www.designtokens.org/TR/2025.10/resolver/) is published and calls itself stable. Its merge rules (§6.2 ordering, later wins; §6.3 aliases resolve after the merge) are already how Phases 02 and 07 merge layers (D-05). This phase is only about reading resolver **documents** (the JSON file format with sets and modifiers), which stays a v1 non-goal in the design doc.

**Depends on:** Phase 07 (layers as a live API). The spec-stability condition is met (2025.10 says it is stable). Un-defer when Victor agrees to lift the design doc's v1 non-goal and a consumer asks for resolver documents.

**Can run in parallel with:** anything; it is gated on the spec, not on other phases.

**Why an extra phase:** the design doc names this as a known later step; tracking it here keeps v1 from accidentally depending on a draft.

## Scope

- Watching the DTCG Resolver Module and Format Module for stable revisions, and recording changes that affect AmberIndex.
- Reading resolver documents into `TokenSet` layer stacks, including modifiers (conditional sources selected by input) and input validation (§6.1).
- A compatibility policy for future Format Module versions.

### Out of scope

- Implementing draft specs.

## Features

### F17.1 Spec tracking

- [ ] T17.1.1 Record the current state of the Resolver Module and any Format Module errata in `project_facts.md`, and add a release-time check to the `/release` skill to re-check them. **Accept:** registered.

### F17.2 Resolver documents to layer stacks

- [ ] T17.2.1 Write the failing tests (resolution, change events) from the Resolver Module 2025.10 examples: a resolver document produces the expected layer stack and resolved values; switching a modifier raises exactly the changed paths. **Accept:** red.
- [ ] T17.2.2 Implement. **Accept:** tests green; existing layer API unchanged.

### F17.3 Format version policy

- [ ] T17.3.1 Decide how AmberIndex handles a file written for a newer Format Module revision (lenient read with errors for unknown constructs, kept raw). **Accept:** decision recorded in `project_decisions.md`.

## Done when

- Resolver documents load into layer stacks with conformance tests from the stable spec; the version policy is recorded; `CHANGELOG.md` updated.

## Decisions

- None yet.

## Open questions

- [ ] The Resolver Module 2025.10 now says it is stable, which answers the design doc's "once that spec is stable". Should reading resolver documents move into v1, or stay after v1 as the design doc's non-goal says? Needs Victor. Recommendation: stay after v1; the merge semantics are already followed.
