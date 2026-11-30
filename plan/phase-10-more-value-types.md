# Phase 10: The remaining official DTCG types

> **Status**: In Progress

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
- Parsing and the value type are done (`TokenDimension`, `TokenValueParsers.TryParseDimension`, tests in `Resolution/DimensionValueTests.cs` and `Conformance/SingleValueTypeSuiteTests.cs`); the alias cases and `GetDimension` wait for the resolver (`TokenSet`).

### F10.2 `duration`

- [x] T10.2.1 Write the failing tests (resolution): `ms` and `s` values; conversion to `TimeSpan`; negative values handled per spec reading. **Accept:** red.
- [ ] T10.2.2 Implement `TokenDuration` with `ToTimeSpan()` and `GetDuration`. **Accept:** tests green.
- `TokenDuration`, `ToTimeSpan()` and `TokenValueParsers.TryParseDuration` are done; `GetDuration` waits for the resolver.

### F10.3 `color`

- [ ] T10.3.1 Read the spec's color model and record the supported color spaces, component ranges, `none` handling and `hex` rules in `project_facts.md`. **Accept:** reviewed by the `dtcg-expert` agent.
- [ ] T10.3.2 Write the failing tests (resolution): `srgb` with components and alpha; `hex` only; other spaces (`display-p3`, `oklch`, `hsl` and the rest) parsed and exposed; `$ref` into a component; conversion to 8-bit sRGB RGBA with documented gamut handling. **Accept:** red.
- [ ] T10.3.3 Implement `TokenColor` and `GetColor`, with `srgb` conversion first and other spaces' conversions added one by one with reference values. **Accept:** tests green; conversions match published reference values within a stated tolerance.
- `TokenColor` (every space parsed, ranges checked, no conversion) and `TokenValueParsers.TryParseColor` are done. Open: the color model in `project_facts.md` with the `dtcg-expert` review (T10.3.1), `$ref` into a component and `GetColor` (resolver), and the conversions.

### F10.7 `fontWeight`

- [ ] T10.7.1 Write the failing tests (resolution, error kinds) from spec 8.4: numeric weights from 1 to 1000; each named value in the spec's table maps to its number; out-of-range numbers and unknown names are errors; aliases to font weights. **Accept:** red.
- [ ] T10.7.2 Implement `TokenFontWeight` and `GetFontWeight`. **Accept:** tests green; round trip unchanged.
- `TokenFontWeight` and `TokenValueParsers.TryParseFontWeight` are done; the alias cases and `GetFontWeight` wait for the resolver.

### F10.8 `fontFamily`

- [ ] T10.8.1 Write the failing tests (resolution) from spec 8.3: a single family name; an array of names in fallback order; an empty array or a non-string entry is an error; aliases to font families. **Accept:** red.
- [ ] T10.8.2 Implement `TokenFontFamily` (an ordered list of names) and `GetFontFamily`. **Accept:** tests green.
- `TokenFontFamily` and `TokenValueParsers.TryParseFontFamily` are done; the alias cases and `GetFontFamily` wait for the resolver.

### F10.9 `cubicBezier`

- [ ] T10.9.1 Write the failing tests (resolution, error kinds) from spec 8.6: four numbers; x values outside [0, 1] are an error; y values may be any number; aliases and `$ref` into one coordinate. **Accept:** red.
- [ ] T10.9.2 Implement `TokenCubicBezier` and `GetCubicBezier`, with an evaluation helper for game easing if the owner wants it (decide). **Accept:** tests green.
- `TokenCubicBezier` and `TokenValueParsers.TryParseCubicBezier` are done, with no evaluation helper (open question below); the alias and `$ref` cases and `GetCubicBezier` wait for the resolver.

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
- Round trips stay byte-identical for every type; tests green on `net10.0` and the `net48` host; AOT smoke green; `CHANGELOG.md` updated per type.

## Decisions

- Chose one feature per type so each ships separately, in the owner's order, with composites last because their sub-values reuse the single-value types.
- Decided by recommendation: the single-value types are public readonly structs holding the file's own value and unit, numbers as `double` (object model section 4): `TokenDimension` (`Value`, `Unit`: `TokenDimensionUnit.Px`/`Rem`), `TokenDuration` (`Value`, `Unit`: `TokenDurationUnit.Milliseconds`/`Seconds`), `TokenColor` (`ColorSpace`, `Component0` to `Component2`, `Alpha`, `Hex`), `TokenFontWeight` (`Value`, `Keyword`), `TokenFontFamily` (`Names`), `TokenCubicBezier` (`X1`, `Y1`, `X2`, `Y2`). The enums carry the `Token` prefix because a bare `ColorSpace` collides with `UnityEngine.ColorSpace` in Unity consumers. Public constructors reject what the spec rules out (NaN, infinities, out-of-range values), so a typed edit can never write an invalid value. Rejected: `float` values (the resolved model stores `double`) and a string unit (an unknown unit never becomes a typed value, see below).
- Decided by recommendation: equality compares the value as written. `TokenFontWeight` compares `Value` and `Keyword` (ordinal), so `"bold"` is not `700` and `"black"` is not `"heavy"`; `TokenDimension`, `TokenDuration`, `TokenColor` and `TokenCubicBezier` compare every member (`1000ms` is not `1s`; `Hex` ordinal). The one exception is `TokenFontFamily`, which compares names in order, so a string equals a one-element array (the spec gives the string form no other meaning). `0` equals `-0` everywhere. Rejected: `TokenFontWeight` equal by `Value` only, which made it the only type to ignore part of what it holds.
- Decided by recommendation: the parsers are internal (`TokenValueParsers.TryParse<Type>(RawTokenValue, out value, out ValueParseError)`), read the raw UTF-8 with `Utf8JsonReader` (comments and trailing commas allowed, D-03) and parse numbers with `JsonNumber` (D-08). They check first that the whole value is one well-formed JSON value whose strings all decode (an escaped lone surrogate or invalid UTF-8 is `InvalidString`), never throw (an `InvalidOperationException` backstop also maps to `InvalidString`), read duplicate members last-one-wins (D-07), and ignore members other than the type's own (they stay in the raw text). When a value has several problems, each parser checks its members in a fixed order (`value` then `unit`; `colorSpace`, `components`, `alpha`, then the component count and ranges), the first bad array element in document order wins, and an error-class reason replaces a Violation-class one. Range checks use the nearest `double` to the lexeme (A30). A `cubicBezier` stops reading at a fifth element. The reader's `MaxDepth` is the default 64 and must match the document loader's, or a deep value the loader accepted would come back `MalformedJson`. Empty `fontFamily` names are accepted (8.3 asks only for strings); `new TokenFontFamily()` is the struct default, with no names.
- Decided (coordinator ruling, extended by recommendation): a `dimension` unit other than `px`/`rem`, a `duration` unit other than `ms`/`s` and a `colorSpace` the Color Module does not list are Violations (a warning by default, an error under `Strict`), and the token is kept raw. The units and spaces compare case-sensitively. Color spaces get the same rule as units because Color Module 4.3 says later versions may add spaces. The component count and ranges are checked only for a known space (`cmyk` would have four components).
- Decided by recommendation (A27): the pre-2025.10 string forms parse with a `LegacyStringForm` warning. A color is `#rgb`, `#rgba`, `#rrggbb` or `#rrggbbaa` and reads as `srgb`, each channel the byte divided by 255; a dimension or duration is a JSON number lexeme followed directly by `px`/`rem` or `ms`/`s` (`"16px"`, `"0.5s"`). Any other string is the wrong kind (`"red"`, `"16em"`, `".5rem"`, `"16 px"`).
- Decided by recommendation, spec silent: negative dimensions and durations are accepted (8.2 and 8.5 say only "integer or floating-point"; the suite has a negative `letterSpacing`), and fractional font weights are accepted (8.4 requires only a number in [1, 1000]).
- Decided by recommendation: color components follow the Color Module 4.2 ranges as written: RGB and XYZ spaces `[0, 1]`; `hsl`/`hwb` hue `[0, 360)` then `[0, 100]`; `lab`/`lch` lightness `[0, 100]`; `oklab`/`oklch` lightness `[0, 1]`; chroma at least 0; hue `[0, 360)`; `a`/`b` unbounded. `"none"` is allowed in any component (read as `null`) and is case-sensitive. `alpha` is a number in `[0, 1]` and defaults to 1. `hex` is `#` and six hex digits in either case, kept as written and not checked against the components (Color Module 4.1 makes no such rule). A bad `hex` (wrong format, wrong JSON kind, alias text) is only the `InvalidHex` warning: AmberIndex never uses the fallback, so the color parses from its components with `Hex` null. `TokenColor.ComponentCount` (3 today) and `GetComponent(index)` let callers handle a later Color Module space with another count. The XYZ range excludes the D65 white point; see `upstream_outstanding_issues.md`.
- Decided by recommendation (A18): a curly-brace string inside a non-composite value (`{"value": "{n}", "unit": "px"}`, a color component, a `cubicBezier` element, a `fontFamily` entry) is `ReferenceNotAllowed`, not a reference. A whole-value alias or a `{"$ref": ...}` object anywhere in the value is `UnresolvedReference`. Values that contain `$ref` (spec Examples 35 and 36) are the resolver's job: it either substitutes the references before parsing or calls an internal parser overload with a `$ref` callback. The resolver branch makes that choice.
- Decided by recommendation (answers the `rem` open question): no implicit `rem` conversion; `TokenDimension.ToPixels(rootFontSizePixels)` takes the base size from the caller. `TokenDuration.ToTimeSpan()` computes ticks itself, rounding to the nearest tick (ties to even), because `TimeSpan.FromMilliseconds` rounds to whole milliseconds on .NET Framework and not on `net10.0`. It throws `OverflowException` beyond `TimeSpan`, and `ToPixels` throws `OverflowException` when the result is beyond `double`. A legacy string whose number is a valid lexeme beyond `double` (`"1e400px"`) is `NumberOutOfRange`, like the object form.
- Intended `TokenErrorKind` mapping for the resolver (Phase 02's kinds; the resolver branch owns the enum). Severity is fixed per kind (object model section 5), so the Violation-class reasons need Violation-class kinds:

  | `ValueParseError` | `TokenErrorKind` | Class |
  |---|---|---|
  | `WrongJsonKind`, `MissingProperty`, `InvalidKeyword`, `OutOfRange`, `WrongArrayLength`, `ReferenceNotAllowed`, `InvalidString` | `TypeMismatch` | E |
  | `NumberOutOfRange` | `NumberOutOfRange` | E |
  | `UnknownUnit`, `UnknownColorSpace` | new Violation kinds `UnknownUnit` and `UnknownColorSpace`; the token stays raw | V |
  | `LegacyStringForm` (on success) | new Violation kind `LegacyValueForm`; the typed value is used | V |
  | `InvalidHex` (on success) | new Violation kind `InvalidColorHex`; the color is used with `Hex` null | V |
  | `UnresolvedReference` | none: the resolver substitutes references first, so seeing it is a resolver bug | |
  | `MalformedJson` | none: a reader-produced value is always well-formed | |

## Open questions

- [ ] Color: which conversions do games need (probably only to sRGB), and is a full color-space library in scope? Recommendation: parse every space, convert only `srgb`, `srgb-linear`, `hsl` and `hex` at first.
- [x] `rem` to `px` needs a base font size the spec does not define. Decided by recommendation: no implicit conversion; `TokenDimension.ToPixels(rootFontSizePixels)` takes the base size.
- [x] Severity of a value-shape error once a type is resolved. Decided by recommendation: Error class (`TypeMismatch`), and the typed check replaces Phase 02's cheap check; see `project_decisions.md`, Diagnostics and `Strict` (Phase 10 typed values).
- [x] New `TokenErrorKind` members for the resolver branch. Decided by recommendation: `UnknownUnit`, `UnknownColorSpace`, `LegacyValueForm` and `InvalidColorHex`, all Violations; see the same `project_decisions.md` entry and the mapping table.
- [ ] `cubicBezier`: provide an easing evaluation helper (useful for games, but beyond reading the value)? Recommendation: yes, small and allocation-free; beyond design doc, Victor to review.
