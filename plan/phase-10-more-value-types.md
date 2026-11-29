# Phase 10: The remaining official DTCG types

> **Status**: Planning

**Goal:** Consumers read and edit every remaining official DTCG type as a typed value instead of raw JSON, added in a fixed order: `dimension`, `duration`, `color`, `fontWeight`, `fontFamily`, `cubicBezier`, then the composite types `strokeStyle`, `border`, `transition`, `shadow`, `gradient` and `typography`, with aliases and `$ref` resolved inside composite values.

**Design doc:** DTCG spec coverage rows `dimension`, `duration` ("Next types to resolve; units `px`/`rem`, `ms`/`s`"), `color` ("Needs a color space model"), "Other types ... Only on demand". Owner override (see `project_decisions.md`, Scope and format): official DTCG types only, all of them, in the order above, instead of "only on demand" and instead of the design doc's `boolean`/`string` game types, which move to Phase 18 (non-standard type extensions).

**Depends on:** Phase 02 (raw values, `$ref` into sub-properties). Typed edits (F10.5) depend on Phase 03; typed handles (F10.6) on Phase 07.

**Can run in parallel with:** Phases 03 to 09. Each type is its own feature and its own PR.

**Why an extra phase:** the design doc plans these types as next; the owner wants the full official set; and Phase 06 (`TimeSpan` and color mapping) and Phase 19 (rich previews) need them.

**Feature order:** features appear below in implementation order. IDs are stable handles, so the new single-value types (F10.7 to F10.9) sit before F10.4 in the text.

## Scope

- Single-value types: `dimension` and `duration` as value-plus-unit structs (unit conversion only where lossless: `s` to `ms`; `rem` to `px` only with a consumer-supplied base size); `color` per the spec's color model (color space, components including `none`, alpha, `hex`) with conversion to sRGB for game use; `fontWeight` (number 1 to 1000 or one of the spec's named values); `fontFamily` (a string or an array of strings); `cubicBezier` (four numbers, x values in [0, 1]).
- Composite types, after the types their sub-values use: `strokeStyle`, `border` (color, dimension, strokeStyle), `transition` (duration, cubicBezier), `shadow` (color, dimension; single or array), `gradient` (color stops with positions), `typography` (fontFamily, dimension, fontWeight, number), each with sub-value aliases resolved.
- Typed accessors (`GetDimension`, `GetDuration`, `GetColor`, and one per later type), handles and value edits for each.
- Until a type's feature lands, its tokens stay raw JSON: they parse, keep their raw value and round-trip byte-identically.

### Out of scope

- The non-standard `boolean` and `string` types and any vendor type: kept raw here; `boolean`/`string` are Phase 18 (Future).
- Math expressions (not in the spec).
- Rendering or platform conversion (CSS strings and so on: Style Dictionary's job).

## Features

### F10.1 `dimension`

- [ ] T10.1.1 Write the failing tests (resolution, error kinds): `{"value": 16, "unit": "px"}` and `rem`; unit required even for `0` (spec 8.2); unknown unit is an error under `Strict` and kept raw otherwise (decide); aliases to dimensions. **Accept:** red.
- [ ] T10.1.2 Implement `TokenDimension` and `GetDimension`/`TryGetDimension`. **Accept:** tests green; no change to how the token round-trips.

### F10.2 `duration`

- [ ] T10.2.1 Write the failing tests (resolution): `ms` and `s` values; conversion to `TimeSpan`; negative values handled per spec reading. **Accept:** red.
- [ ] T10.2.2 Implement `TokenDuration` with `ToTimeSpan()` and `GetDuration`. **Accept:** tests green.

### F10.3 `color`

- [ ] T10.3.1 Read the spec's color model and record the supported color spaces, component ranges, `none` handling and `hex` rules in `project_facts.md`. **Accept:** reviewed by the `dtcg-expert` agent.
- [ ] T10.3.2 Write the failing tests (resolution): `srgb` with components and alpha; `hex` only; other spaces (`display-p3`, `oklch`, `hsl` and the rest) parsed and exposed; `$ref` into a component; conversion to 8-bit sRGB RGBA with documented gamut handling. **Accept:** red.
- [ ] T10.3.3 Implement `TokenColor` and `GetColor`, with `srgb` conversion first and other spaces' conversions added one by one with reference values. **Accept:** tests green; conversions match published reference values within a stated tolerance.

### F10.7 `fontWeight`

- [ ] T10.7.1 Write the failing tests (resolution, error kinds) from spec 8.4: numeric weights from 1 to 1000; each named value in the spec's table maps to its number; out-of-range numbers and unknown names are errors; aliases to font weights. **Accept:** red.
- [ ] T10.7.2 Implement `TokenFontWeight` and `GetFontWeight`. **Accept:** tests green; round trip unchanged.

### F10.8 `fontFamily`

- [ ] T10.8.1 Write the failing tests (resolution) from spec 8.3: a single family name; an array of names in fallback order; an empty array or a non-string entry is an error; aliases to font families. **Accept:** red.
- [ ] T10.8.2 Implement `TokenFontFamily` (an ordered list of names) and `GetFontFamily`. **Accept:** tests green.

### F10.9 `cubicBezier`

- [ ] T10.9.1 Write the failing tests (resolution, error kinds) from spec 8.6: four numbers; x values outside [0, 1] are an error; y values may be any number; aliases and `$ref` into one coordinate. **Accept:** red.
- [ ] T10.9.2 Implement `TokenCubicBezier` and `GetCubicBezier`, with an evaluation helper for game easing if the owner wants it (decide). **Accept:** tests green.

### F10.4 Composite types

One feature-sized PR per type, in this order, each after the single-value types it uses.

- [ ] T10.4.1 For each composite type, write the failing tests (resolution) from its spec section (9.3 `strokeStyle`, 9.4 `border`, 9.5 `transition`, 9.6 `shadow` including arrays, 9.7 `gradient` with stop clamping, 9.8 `typography`), including aliases inside sub-values and sub-values of the wrong type. **Accept:** red, one PR per type.
- [ ] T10.4.2 Implement the type's reader struct and accessor, reusing the single-value types for its sub-values. **Accept:** tests green; round trip unchanged.

### F10.5 Typed edits

- [ ] T10.5.1 Write the failing tests (edit before/after): `SetValue` with each typed value (`TokenDimension`, `TokenDuration`, `TokenColor` and the later types) replaces only the value text and keeps the object's member order and formatting where the shape is unchanged. **Accept:** red; requires Phase 03.
- [ ] T10.5.2 Implement typed edits by editing sub-value spans, not rewriting the object. **Accept:** tests green.

### F10.6 Typed handles and mapping hooks

- [ ] T10.6.1 Write the failing tests (change events): typed handles for each new type update on reload; Phase 06's mapper can target `TimeSpan`, dimension and color structs. **Accept:** red; requires Phase 07.
- [ ] T10.6.2 Implement. **Accept:** tests green; AOT smoke reads each new type.

## Done when

- Every official DTCG type is typed, editable and available as a handle, with conformance tests per spec section.
- Round trips stay byte-identical for every type; tests green on `net8.0`, `net10.0` and the `net48` host; AOT smoke green; `CHANGELOG.md` updated per type.

## Decisions

- Chose one feature per type so each ships separately, in the owner's order, with composites last because their sub-values reuse the single-value types.

## Open questions

- [ ] Color: which conversions do games need (probably only to sRGB), and is a full color-space library in scope? Recommendation: parse every space, convert only `srgb`, `srgb-linear`, `hsl` and `hex` at first.
- [ ] `rem` to `px` needs a base font size the spec does not define. Recommendation: no implicit conversion; an overload takes the base size.
- [ ] `cubicBezier`: provide an easing evaluation helper (useful for games, but beyond reading the value)? Recommendation: yes, small and allocation-free; beyond design doc, Victor to review.
