# Phase 10: The remaining official DTCG types

> **Status**: In Progress

**Goal:** Consumers read and edit every remaining official DTCG type as a typed value instead of raw JSON, added in a fixed order: `dimension`, `duration`, `color`, `fontWeight`, `fontFamily`, `cubicBezier`, then the composite types `strokeStyle`, `border`, `transition`, `shadow`, `gradient` and `typography`, with aliases and `$ref` resolved inside composite values.

**Design doc:** DTCG spec coverage rows `dimension`, `duration` ("Next types to resolve; units `px`/`rem`, `ms`/`s`"), `color` ("Needs a color space model"), "Other types ... Only on demand". Owner override (see `project_decisions.md`, Scope and format): official DTCG types only, all of them, in the order above, instead of "only on demand" and instead of the design doc's `boolean`/`string` game types, which move to Phase 18 (non-standard type extensions).

**Depends on:** Phase 02 (raw values, `$ref` into sub-properties). Typed edits (F10.5) depend on Phase 03; typed handles (F10.6) on Phase 07.

**Can run in parallel with:** Phases 03 to 09. Each single-value type is its own feature and its own PR; the six composite types share one feature and one PR (F10.4).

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

One PR for all six types, after the single-value types they use: they share one parser infrastructure (sub-value slicing, reference listing, member order) and are reviewed together (decided by recommendation, see Decisions).

- [ ] T10.4.1 For each composite type, write the failing tests (resolution) from its spec section (9.3 `strokeStyle`, 9.4 `border`, 9.5 `transition`, 9.6 `shadow` including arrays, 9.7 `gradient` with stop clamping, 9.8 `typography`), including aliases inside sub-values and sub-values of the wrong type. **Accept:** red.
- [ ] T10.4.2 Implement the type's reader struct and accessor, reusing the single-value types for its sub-values. **Accept:** tests green; round trip unchanged.
- The six value types (`TokenStrokeStyle`, `TokenBorder`, `TokenTransition`, `TokenShadow` with `TokenShadowItem`, `TokenGradient` with `TokenGradientStop`, `TokenTypography`) and their parsers (`TokenValueParsers.TryParse<Type>`, which list each reference as a `ValueReference`) are done, with tests in `Resolution/*ValueTests.cs`, `Resolution/CompositeReferenceTests.cs` and `Conformance/CompositeTypeSuiteTests.cs`. Substituting the listed references (the alias cases, with A19's reading for array elements), and the accessors (`GetBorder` and the rest), wait for the resolver (`TokenSet`).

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

- A19, decided by recommendation: an alias element of a `shadow` or `gradient` array whose target value is a one-item array stands for that item (spec Example 57); a target whose value is a single object stands for that object; a target holding several items is a `TypeMismatch` on that element, because 9.1 forbids flattening; a `$ref` element must point at one shadow object or gradient stop (same text as matrix A19). The parsers only record such elements as `ValueReference`; the resolver applies this rule. Extra members in a composite (9.2) map to the existing `InvalidMember` Violation kind.
- Chose one feature per type so each ships separately, in the owner's order, with composites last because their sub-values reuse the single-value types. Decided by recommendation for the composites: one feature and one PR for all six (F10.4), not one per type, because they share the parser infrastructure and the same review questions (reference listing, member order, extra members); rejected: six PRs that would each re-review that infrastructure.
- Decided by recommendation: the single-value types are public readonly structs holding the file's own value and unit, numbers as `double` (object model section 4): `TokenDimension` (`Value`, `Unit`: `TokenDimensionUnit.Px`/`Rem`), `TokenDuration` (`Value`, `Unit`: `TokenDurationUnit.Milliseconds`/`Seconds`), `TokenColor` (`ColorSpace`, `Component0` to `Component2`, `Alpha`, `Hex`), `TokenFontWeight` (`Value`, `Keyword`), `TokenFontFamily` (`Names`), `TokenCubicBezier` (`X1`, `Y1`, `X2`, `Y2`). The enums carry the `Token` prefix because a bare `ColorSpace` collides with `UnityEngine.ColorSpace` in Unity consumers. Public constructors reject what the spec rules out (NaN, infinities, out-of-range values), so a typed edit can never write an invalid value. Rejected: `float` values (the resolved model stores `double`) and a string unit (an unknown unit never becomes a typed value, see below).
- Decided by recommendation: equality compares the value as written. `TokenFontWeight` compares `Value` and `Keyword` (ordinal), so `"bold"` is not `700` and `"black"` is not `"heavy"`; `TokenDimension`, `TokenDuration`, `TokenColor` and `TokenCubicBezier` compare every member (`1000ms` is not `1s`; `Hex` ordinal). The one exception is `TokenFontFamily`, which compares names in order, so a string equals a one-element array (the spec gives the string form no other meaning). `0` equals `-0` everywhere. Rejected: `TokenFontWeight` equal by `Value` only, which made it the only type to ignore part of what it holds.
- Decided by recommendation: the parsers are internal (`TokenValueParsers.TryParse<Type>(RawTokenValue, out value, out ValueParseError)`), read the raw UTF-8 with `Utf8JsonReader` (comments and trailing commas allowed, D-03) and parse numbers with `JsonNumber` (D-08). They check first that the whole value is one well-formed JSON value whose strings all decode (an escaped lone surrogate or invalid UTF-8 is `InvalidString`), never throw (an `InvalidOperationException` backstop also maps to `InvalidString`), read duplicate members last-one-wins (D-07), and ignore members other than the type's own (they stay in the raw text). When a value has several problems, each parser checks its members in a fixed order (`value` then `unit`; `colorSpace`, `components`, `alpha`, then the component count and ranges), the first bad array element in document order wins, and an error-class reason replaces a Violation-class one. Range checks use the nearest `double` to the lexeme (A30). A `cubicBezier` stops reading at a fifth element. The reader's `MaxDepth` is the default 64 and must match the document loader's, or a deep value the loader accepted would come back `MalformedJson`. Empty `fontFamily` names are accepted (8.3 asks only for strings); `new TokenFontFamily()` is the struct default, with no names.
- Decided (coordinator ruling, extended by recommendation): a `dimension` unit other than `px`/`rem`, a `duration` unit other than `ms`/`s` and a `colorSpace` the Color Module does not list are Violations (a warning by default, an error under `Strict`), and the token is kept raw. The units and spaces compare case-sensitively. Color spaces get the same rule as units because Color Module 4.3 says later versions may add spaces. The component count and ranges are checked only for a known space (`cmyk` would have four components).
- Decided by recommendation (A27): the pre-2025.10 string forms parse with a `LegacyStringForm` warning. A color is `#rgb`, `#rgba`, `#rrggbb` or `#rrggbbaa` and reads as `srgb`, each channel the byte divided by 255; a dimension or duration is a JSON number lexeme followed directly by `px`/`rem` or `ms`/`s` (`"16px"`, `"0.5s"`). Any other string is the wrong kind (`"red"`, `"16em"`, `".5rem"`, `"16 px"`).
- Decided by recommendation, spec silent: negative dimensions and durations are accepted (8.2 and 8.5 say only "integer or floating-point"; the suite has a negative `letterSpacing`), and fractional font weights are accepted (8.4 requires only a number in [1, 1000]).
- Decided by recommendation: color components follow the Color Module 4.2 ranges as written: RGB and XYZ spaces `[0, 1]`; `hsl`/`hwb` hue `[0, 360)` then `[0, 100]`; `lab`/`lch` lightness `[0, 100]`; `oklab`/`oklch` lightness `[0, 1]`; chroma at least 0; hue `[0, 360)`; `a`/`b` unbounded. `"none"` is allowed in any component (read as `null`) and is case-sensitive. `alpha` is a number in `[0, 1]` and defaults to 1. `hex` is `#` and six hex digits in either case, kept as written and not checked against the components (Color Module 4.1 makes no such rule). A bad `hex` (wrong format, wrong JSON kind, alias text) is only the `InvalidHex` warning: AmberIndex never uses the fallback, so the color parses from its components with `Hex` null. `TokenColor.ComponentCount` (3 today) and `GetComponent(index)` let callers handle a later Color Module space with another count. The XYZ range excludes the D65 white point; see `upstream_outstanding_issues.md`.
- Decided by recommendation (A18): a curly-brace string inside a non-composite value (`{"value": "{n}", "unit": "px"}`, a color component, a `cubicBezier` element, a `fontFamily` entry) is `ReferenceNotAllowed`, not a reference. A whole-value alias or a `{"$ref": ...}` object anywhere in the value is `UnresolvedReference`, where a `$ref` object is one whose only member is `$ref` with a string value (A07, object model section 3); with siblings or a non-string value it is ordinary content (a `{"$ref": "#/a", "value": 4, "unit": "px"}` dimension parses, its `$ref` ignored like any extra member). `UnresolvedReference` ranks below every other failure in every parser, because a substitution cannot supply a missing member, change an array length or bring another number into range: a `$ref` color component beside two components is `WrongArrayLength`, beside an out-of-range one `OutOfRange`, and beside an unknown `colorSpace` the Violation `UnknownColorSpace`; a `cubicBezier` with a `$ref` element and five elements is `WrongArrayLength`. A whole `components` `$ref` leaves the count unknown, so it is not checked. Values that contain `$ref` (spec Examples 35 and 36) are the resolver's job: it either substitutes the references before parsing or calls an internal parser overload with a `$ref` callback. The resolver branch makes that choice.
- Decided by recommendation (answers the `rem` open question): no implicit `rem` conversion; `TokenDimension.ToPixels(rootFontSizePixels)` takes the base size from the caller. `TokenDuration.ToTimeSpan()` computes ticks itself, rounding to the nearest tick (ties to even), because `TimeSpan.FromMilliseconds` rounds to whole milliseconds on .NET Framework and not on `net10.0`. It throws `OverflowException` beyond `TimeSpan`, and `ToPixels` throws `OverflowException` when the result is beyond `double`. A legacy string whose number is a valid lexeme beyond `double` (`"1e400px"`) is `NumberOutOfRange`, like the object form.
- Decided by recommendation: the composite types are public readonly structs like the single-value ones, holding the single-value types for their sub-values: `TokenStrokeStyle` (`Keyword`, or `DashArray` and `LineCap`; enums `TokenStrokeStyleKeyword` and `TokenLineCap`), `TokenBorder` (`Color`, `Width`, `Style`), `TokenTransition` (`Duration`, `Delay`, `TimingFunction`), `TokenShadow` (`Shadows`, a list of `TokenShadowItem`: `Color`, `OffsetX`, `OffsetY`, `Blur`, `Spread`, `Inset`; one constructor without `inset` for a drop shadow and one with it, not an optional parameter), `TokenGradient` (`Stops`, a list of `TokenGradientStop`: `Color`, `Position`) and `TokenTypography` (`FontFamily`, `FontSize`, `FontWeight`, `LetterSpacing`, `LineHeight` as `double`). Lists are copied into read-only collections exposed as `IReadOnlyList<T>` and must be non-empty; `TokenShadow` and `TokenGradient` take a `params` array or an `IEnumerable<T>`, `TokenStrokeStyle` an `IEnumerable<TokenDimension>`. Equality is member-wise with each sub-value's own written-form equality. A single shadow object is a one-item `TokenShadow` and equals a one-element array, like `fontFamily`'s string. Constructors reject what no file can hold (an empty list, an undefined enum value, a default `TokenFontFamily` or `TokenFontWeight` in a typography, a NaN or infinite line height, a stop position outside [0, 1]); `default` of each is documented. Rejected: `TokenShadowLayer` (a "layer" is a `TokenDocument` in a `TokenSet`, project_facts.md vocabulary), and a bare list as the shadow or gradient value (no value equality for change events).
- Decided by recommendation: the composite parsers share the single-value parsers' contract (well-formedness and string-decode check first, never throw, `InvalidOperationException` backstop, D-07, comments and trailing commas) and parse every single-value sub-value with that type's own parser, so its warnings and reasons carry through (a legacy `"#ff0000"` border color parses with `LegacyStringForm`, which makes the suite's `border-wrong-color-type` invalid under `Strict`). Members are checked in the order the spec section lists them; array elements in document order; an error-class reason replaces a Violation-class one; any other failure replaces `UnresolvedReference`, the same rule as the single-value parsers (above), so a `$ref` inside a sub-value never hides another problem (the suite's `composite-json-pointer-missing-required` is `MissingProperty`). A success carries one warning: the first in checking order, then the extra-member warning.
- Decided by recommendation (spec 9.2): a member a composite does not define (in the value, a shadow object or a gradient stop) is the `UnknownMember` warning: the value parses and the member stays in the raw text, a Violation (an error under `Strict`) reported as the existing `InvalidMember` kind. Not an error, because 9.2 uses no RFC 2119 keyword and lenient reading must keep a usable value; not ignored as in the single-value types, because 9.2 names extra sub-values specifically. `$`-prefixed members get the same treatment.
- Decided by recommendation (answers the R6 shape question for composites): the parsers never follow references; on `UnresolvedReference` they list each one as an internal `ValueReference`: `Pointer` (RFC 6901 from the `$value`: `""`, `/color`, `/dashArray/0`, `/1/position`, `/style/dashArray/0`), `Type` (the DTCG type the resolved sub-value must have; for a shadow or gradient array element, the composite's own type; `null` where no type fits), `IsReference` (true when the sub-value is itself an alias or `$ref` object; false when it is a single-value sub-value with `$ref` inside, such as a color's `components`), `Syntax` (`Curly` or `Pointer`; always `Pointer` when `IsReference` is false) and the byte span within the raw value. Pointer strings are built only when a reference is listed, so a parse that finds none allocates no pointer. A reference inside a nested composite (`border.style`) is listed at its full pointer. The list is non-empty exactly when the error is `UnresolvedReference`. A curly alias counts where a token may stand (a composite sub-value or an array element, A18); at `lineCap`, `inset` or a whole `dashArray`, which no token type fills, it is `ReferenceNotAllowed`, while a `$ref` there is listed with `Type` null.
- Decided by recommendation: `strokeStyle` keywords (9.3.1) and `lineCap` values (`round`, `butt`, `square`, 9.3.2) compare case-sensitively, like `fontWeight` names; anything else is `InvalidKeyword`. An empty `dashArray` is `WrongArrayLength` (the suite rejects it; the spec only says "an array"); an odd-length one is kept as written (repeating it is the renderer's job, 9.3.2); dash lengths are not range-checked. Empty `shadow` and `gradient` arrays are `WrongArrayLength`. `inset` is an optional JSON boolean, absent meaning `false`, and equal to an explicit `false`. Typography `fontFamily` is a full `fontFamily` value (a string or an array, equal when they hold one name); `lineHeight` is any finite number, kept and not applied ("SHOULD be interpreted as a multiplier of the fontSize").
- Decided by recommendation (9.7, matrix 9.7-6): a gradient stop position outside [0, 1] is clamped silently, and `TokenGradientStop.Position` holds the clamped value, so `42` equals `1`; the file's number stays in the raw text. Silent, not a warning, because the spec defines the out-of-range reading itself ("a value of 42 should be treated as if it were 1") and no suite fixture rejects it; a warning would need a new kind for spec-defined input. Stops are kept in file order, not sorted. The public constructor rejects positions outside [0, 1] so a typed edit never writes one.
- Composite fixture coverage (`Conformance/CompositeTypeSuiteTests.cs`): all 27 positive fixtures of the six composite folders parse, every composite token in every positive fixture parses or reports `UnresolvedReference`, and the 33 negatives of the six folders plus `composite-json-pointer-missing-required` fail with a recorded reason. The five F10.4 reference negatives only the resolver can judge (`composite-ref-to-number-for-dimension`, `composite-ref-to-partial-color`, `composite-ref-wrong-subvalue-type`, `gradient-ref-to-non-gradient-stop`, `stroke-dashArray-ref-wrong-type`) report `UnresolvedReference` listing exactly the offending sub-value. Guards check that every negative of the six folders, and every reference negative with a failing composite token, is recorded.
- Intended `TokenErrorKind` mapping for the resolver (Phase 02's kinds; the resolver branch owns the enum). Severity is fixed per kind (object model section 5), so the Violation-class reasons need Violation-class kinds:

  | `ValueParseError` | `TokenErrorKind` | Class |
  |---|---|---|
  | `WrongJsonKind`, `MissingProperty`, `InvalidKeyword`, `OutOfRange`, `WrongArrayLength`, `ReferenceNotAllowed`, `InvalidString` | `TypeMismatch` | E |
  | `NumberOutOfRange` | `NumberOutOfRange` | E |
  | `UnknownUnit`, `UnknownColorSpace` | new Violation kinds `UnknownUnit` and `UnknownColorSpace`; the token stays raw | V |
  | `LegacyStringForm` (on success) | new Violation kind `LegacyValueForm`; the typed value is used | V |
  | `InvalidHex` (on success) | new Violation kind `InvalidColorHex`; the color is used with `Hex` null | V |
  | `UnknownMember` (on success) | existing Violation kind `InvalidMember` (its "When" gains extra composite members, spec 9.2); the typed value is used | V |
  | `UnresolvedReference` | none: the resolver substitutes references first (the composite parsers list them as `ValueReference`s), so seeing it after substitution is a resolver bug | |
  | `MalformedJson` | none: a reader-produced value is always well-formed | |

## Open questions

- [ ] Color: which conversions do games need (probably only to sRGB), and is a full color-space library in scope? Recommendation: parse every space, convert only `srgb`, `srgb-linear`, `hsl` and `hex` at first.
- [x] `rem` to `px` needs a base font size the spec does not define. Decided by recommendation: no implicit conversion; `TokenDimension.ToPixels(rootFontSizePixels)` takes the base size.
- [x] Severity of a value-shape error once a type is resolved. Decided by recommendation: Error class (`TypeMismatch`), and the typed check replaces Phase 02's cheap check; see `project_decisions.md`, Diagnostics and `Strict` (Phase 10 typed values).
- [x] New `TokenErrorKind` members for the resolver branch. Decided by recommendation: `UnknownUnit`, `UnknownColorSpace`, `LegacyValueForm` and `InvalidColorHex`, all Violations; see the same `project_decisions.md` entry and the mapping table.
- [ ] `cubicBezier`: provide an easing evaluation helper (useful for games, but beyond reading the value)? Recommendation: yes, small and allocation-free; beyond design doc, so it needs the owner's approval.
