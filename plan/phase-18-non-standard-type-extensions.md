# Phase 18: Non-standard type extensions (`boolean`, `string`)

> **Status**: Future

**Goal:** A consumer reads `boolean` and `string` tokens as typed values (`GetBoolean`, `GetString`, handles, edits), clearly labelled as **non-standard extensions**, the way Terrazzo and some other tools offer them, without weakening AmberIndex's official-types-only default.

**Design doc:** Requirements item 8 ("Game types"); DTCG spec coverage, "Game types" paragraph; Requirement 2 (`GetBoolean`, `GetString`); Prior art (Terrazzo's types). Deferred by owner decision: `boolean` and `string` are **not** DTCG types (spec §8 says every token MUST use one of the spec's types), so AmberIndex supports official types only for now (see `project_decisions.md`, Scope and format).

**Depends on:** Phase 02 (raw handling of unknown types), Phase 03 (value edits), Phase 07 (handles). Un-defer when the owner approves non-standard extensions, or when the DTCG adopts them (proposal #234).

**Can run in parallel with:** anything after its dependencies.

**Why an extra phase:** the owner wants these types eventually, as other tools offer them, but they must be visibly separate from the spec-following core so nobody mistakes them for DTCG types.

## Scope

- `boolean` (`"$value": true`) and `string` (`"$value": "Shubby"`) as `$type` values with plain JSON values, matching Terrazzo's names and DTCG proposal #234; not carried in `$extensions`, which the spec limits to optional metadata.
- Accessors `GetBoolean`/`TryGetBoolean`, `GetString`/`TryGetString`, typed handles and value edits.
- Mapping hooks for Phases 05 and 06 (`bool` and `string` members, enums by name), and typed accessors in Phase 09.

### Out of scope

- Any other non-standard type. Each needs its own owner decision.
- Changing the default: until this phase lands these tokens are raw JSON (they parse, keep their raw value and round-trip byte-identically), and `Strict` keeps rejecting them even after it lands.

## Features

### F18.1 Opt-in and labelling

- [ ] T18.1.1 Decide how the extensions are enabled: on by default in lenient mode (like Terrazzo) or behind an explicit option, and how the API marks them as non-standard (XML docs, a separate namespace or option name). **Accept:** decision recorded in `project_decisions.md`; `Strict` still rejects both types.

### F18.2 `boolean`

- [ ] T18.2.1 Write the failing tests (resolution, error kinds): `true` and `false`; a `boolean` token with a non-boolean value is a type mismatch; aliases to booleans; under `Strict` the type is rejected. **Accept:** red.
- [ ] T18.2.2 Implement resolution, `GetBoolean`/`TryGetBoolean` and a `Boolean` handle. **Accept:** tests green; round trip unchanged.

### F18.3 `string`

- [ ] T18.3.1 Write the failing tests (resolution, error kinds): strings with escapes and non-ASCII; a non-string value is a type mismatch; aliases to strings; under `Strict` the type is rejected. **Accept:** red.
- [ ] T18.3.2 Implement resolution, `GetString`/`TryGetString` and a `String` handle. **Accept:** tests green; round trip unchanged.

### F18.4 Edits and mapping hooks

- [ ] T18.4.1 Write the failing tests (edit before/after): `true` to `false`; a string value with characters that need escaping. **Accept:** red; then green through Phase 03's value edits.
- [ ] T18.4.2 Extend Phases 05, 06 and 09: `bool` and `string` members map to these types, enums may map by name, and generated accessors expose `Boolean`/`String` handles. **Accept:** each phase's tests extended and green.

## Done when

- `boolean` and `string` resolve, edit and bind as handles, documented as non-standard extensions; `Strict` rejects them; tests green on every target; `CHANGELOG.md` updated.

## Decisions

- None yet.

## Open questions

- [x] On by default in lenient mode, or opt-in? Recommendation: opt-in, so AmberIndex's default stays strictly spec-following. Accepted by default 2026-11-30 (owner bulk-accepted the recorded recommendation; not a deliberate owner decision; revisit freely): opt-in.
