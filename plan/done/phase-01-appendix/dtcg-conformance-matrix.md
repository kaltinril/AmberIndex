# DTCG Format Module 2025.10: conformance matrix

> Phase 01, feature F01.1 (tasks T01.1.1, T01.1.2, T01.1.3). Plan appendix; the design doc ([../../../design-token-library.md](../../../design-token-library.md)) stays the source of truth for scope, and [../../../project_decisions.md](../../../project_decisions.md) for what was chosen.

**Spec read:** [Design Tokens Format Module 2025.10](https://www.w3.org/community/reports/design-tokens/CG-FINAL-format-20251028/) (Final Community Group Report, 28 October 2025), fetched and read in full on 2026-11-29. Section numbers and quotes below are from that text.

**Reference implementation read:** [Terrazzo](https://github.com/terrazzoapp/terrazzo) at commit `f4418d2818c3f89f791dc8bd3e7eafe6e77dd6c2` (2026-11-29), `@terrazzo/parser` 2.11.0, `@terrazzo/json-schema-tools` 0.3.0. File and line citations are to that commit. Terrazzo behavior marked "code reading" was read from source and not executed; behavior marked "test" is pinned by a Terrazzo test.

**Official fixtures read:** the DTCG test suite in [design-tokens/community-group `test-suite/`](https://github.com/design-tokens/community-group/tree/main/test-suite) at commit `882ebd6716abef9a46d8ef5fb12e82009d6cee2e` (see T01.1.3). Where the suite takes a position on an ambiguity, it is cited.

**Review:** extracted and checked against the spec text by the `dtcg-expert` agent on 2026-11-29.

## How to read this file

Spec section 1 (Conformance): "The key words MAY, MUST, MUST NOT, SHOULD, and SHOULD NOT in this document are to be interpreted as described in BCP 14 [RFC2119] [RFC8174] when, and only when, they appear in all capitals", and "all authoring guidelines, diagrams, examples, and notes in this specification are non-normative". So only capitalized keywords make rules, and examples never override the normative text (this matters for several ambiguities in T01.1.2). Lower-case "must" and "may" in sections 8 and 9 are not keywords; where such a sentence is clearly a rule it appears with keyword "(none)".

**Columns**

- **ID**: stable row ID (`section-n`). Phase 02's conformance suite (T02.10.1) links each test to an ID.
- **Kw**: the keyword. "(none)" marks normative text without a keyword that AmberIndex must still implement. "MUST (list)" marks one bullet of a "Tools MUST report errors for:" style list, split so each bullet gets a test.
- **v1 behavior**: one of
  - **enforced**: AmberIndex behaves as the rule requires;
  - **reported**: a violation becomes a `TokenError` (error, or warning where stated) in the `Errors` list; load and reload never throw;
  - **kept raw**: the value is kept as raw JSON, round-trips byte-identically and is not validated in v1;
  - **out of scope**: the rule addresses something AmberIndex does not do (HTTP serving, platform code export, design-tool UI).
  "DECIDED (Ann)" means the behavior follows the ruling on ambiguity Ann below.
- **Phase**: owning phase and feature from [../../master-plan.md](../../master-plan.md).
- **Test kind** and **Proposed tests**: the test that proves the row. Kinds follow the owner's list: **Round trip** (load then save with no edits is byte-identical), **Resolution** (resolved values, types and paths), **Error kind** (the exact `TokenErrorKind`, path and severity), **Edit before/after** (an edit changes only the expected text, or is refused with the document unchanged), plus **Change event** for the hot-reload rows. Test names follow `Spec_<section>_<Behavior>`. "None" is used only for rows with no AmberIndex behavior to observe, and says why. Every behavior row also gets a regression test whenever a bug in it is fixed (project rule).

## T01.1.1 Normative statements, sections 4 to 9

### Section 4: File format

| ID | Sec | Kw | Rule | v1 behavior | Phase | Test kind | Proposed tests |
|---|---|---|---|---|---|---|---|
| 4-1 | 4 | (none) | "Design token files are JSON files" | enforced: malformed JSON is a `TokenError`; `//`, `/* */` and trailing commas are accepted and kept byte for byte, rejected under `Strict` (D-03, A01) | 02 F02.1; 03 F03.1 | Error kind; Round trip | `Spec_4_MalformedJsonIsReported`, `Spec_4_CommentsAndTrailingCommasRoundTrip`, `Spec_4_CommentsRejectedUnderStrict` |
| 4.1-1 | 4.1 | SHOULD | Serve token files as `application/design-tokens+json` | out of scope: AmberIndex serves nothing over HTTP | none | None | None (no AmberIndex behavior) |
| 4.1-2 | 4.1 | MAY | Token files may be served as `application/json` | out of scope | none | None | None (no AmberIndex behavior) |
| 4.1-3 | 4.1 | SHOULD | Prefer the specific media type "wherever possible" | out of scope | none | None | None (no AmberIndex behavior) |
| 4.1-4 | 4.1 | MUST | "Tools that can open design token files MUST support both media types" | enforced: load takes a `Stream`, string or bytes and never inspects a media type or file name | 02 F02.1 | Resolution | `Spec_4_1_LoadDoesNotDependOnMediaTypeOrName` |
| 4.2-1 | 4.2 | MAY | Open dialogs may filter to `.tokens` and `.tokens.json` (and should still offer "show all files") | out of scope for the core (loads any stream); applies to the Phase 04 editor's open dialog | 04 | None in core | Phase 04 UI test `Spec_4_2_OpenDialogAlsoOffersAllFiles` (suggested) |
| 4.2-2 | 4.2 | SHOULD | "Tools that can save design token files SHOULD append one of the recommended file extensions" | out of scope for the core (saves to a `Stream`); applies to the Phase 04 editor's Save as | 04 | Edit before/after (editor) | `Spec_4_2_SaveAsAppendsTokensJsonExtension` (Phase 04) |

### Section 5: Design token

| ID | Sec | Kw | Rule | v1 behavior | Phase | Test kind | Proposed tests |
|---|---|---|---|---|---|---|---|
| 5.1-1 | 5.1 | (none) | "An object with a $value property is a token"; `$value` is reserved; "Name and value are both required" | enforced | 02 F02.2 | Resolution | `Spec_5_1_ObjectWithValueIsToken` |
| 5.1-2 | 5.1 | MUST | "A token's name MUST be a valid JSON string as defined in [RFC8259]" | enforced by the JSON reader: a bad escape or invalid UTF-8 is malformed JSON; an escaped name (`"a\u0020b"`) keeps its source text | 02 F02.1, F02.2 | Error kind; Round trip | `Spec_5_1_InvalidStringInNameIsReported`, `Spec_5_1_EscapedNameRoundTrips` |
| 5.1-3 | 5.1 | (none) | "Token names are case-sensitive"; two names differing only in case are valid | enforced: ordinal, case-sensitive paths | 02 F02.2 | Resolution | `Spec_5_1_CaseOnlyNamesAreDistinctTokens` |
| 5.1-4 | 5.1 | MAY | Tools may need to transform names when exporting or displaying | out of scope for the core; the Phase 09 generator maps paths to C# identifiers | 09 | Resolution (generator) | `Spec_5_1_GeneratedIdentifiersKeepCaseOnlyNamesDistinct` (Phase 09) |
| 5.1-5 | 5.1 | MAY | "Tools MAY display a warning when token names differ only by case" | reported as a warning; never an error, not even under `Strict` (DECIDED, A08) | 02 F02.2 | Error kind | `Spec_5_1_CaseOnlyNamesRaiseWarning`, `Spec_5_1_CaseOnlyNamesAllowedUnderStrict` |
| 5.1.1-1 | 5.1.1 | MUST NOT | "token and group names MUST NOT begin with the $ character" | reported: an unknown `$` member is kept raw and round-trips, warning by default, error under `Strict`; never treated as a token or group (DECIDED, A09) | 02 F02.2 | Error kind; Round trip | `Spec_5_1_1_DollarPrefixedNameIsReported`, `Spec_5_1_1_UnknownDollarMemberRoundTrips` |
| 5.1.1-2 | 5.1.1 | MUST NOT | `{`, `}` and `.` "MUST NOT be used anywhere in a token or group name" | reported: invalid-name error; the member is kept and round-trips but is not addressable by path; an edit that would create such a name is refused | 02 F02.2; 03 F03.5, F03.7 | Error kind; Edit before/after | `Spec_5_1_1_NameWithBraceOrPeriodIsReported`, `Spec_5_1_1_RenameToNameWithPeriodIsRefused` |
| 5.2-1 | 5.2 | MAY | "a number of additional properties MAY be added" to a token | enforced: `$description`, `$type`, `$deprecated`, `$extensions` exposed | 02 F02.2 | Resolution | `Spec_5_2_OptionalPropertiesAreExposed` |
| 5.2.1-1 | 5.2.1 | MAY | "Tools MAY use the description in various ways" | enforced: exposed on the token and in the listing | 02 F02.2, F02.8 | Resolution | `Spec_5_2_1_DescriptionIsExposed` |
| 5.2.1-2 | 5.2.1 | MAY | Style guide generators may show the description beside a preview | out of scope | none | None | None (no style guide output) |
| 5.2.1-3 | 5.2.1 | MAY | IDEs may show it as an auto-completion tooltip | out of scope for the core; the Phase 09 generator can emit it as an XML doc comment | 09 | Resolution (generator) | `Spec_5_2_1_GeneratedAccessorCarriesDescription` (Phase 09) |
| 5.2.1-4 | 5.2.1 | MAY | Design tools may show it as a tooltip | out of scope for the core; Phase 04 editor | 04 | None in core | Phase 04 UI test (suggested) |
| 5.2.1-5 | 5.2.1 | MAY | Translation tools may render it as a code comment | out of scope (no platform code generation) | none | None | None (non-goal) |
| 5.2.1-6 | 5.2.1 | MUST | "The value of the $description property MUST be a plain JSON string" | reported: error at the token path; the token's value still resolves (DECIDED, A21) | 02 F02.2 | Error kind | `Spec_5_2_1_NonStringDescriptionIsReported` |
| 5.2.2-1 | 5.2.2 | MUST | Without `$type`, the type "MUST be determined as follows": the referenced token's resolved type if the value is a reference, otherwise the closest parent group's `$type` | enforced; order against section 6.7.3 DECIDED (A05) | 02 F02.3 | Resolution | `Spec_5_2_2_AliasTakesTargetType`, `Spec_5_2_2_TypeInheritedFromNearestGroup`, `Spec_5_2_2_AliasTypeWinsOverGroupType` |
| 5.2.2-2 | 5.2.2 | MUST | If no type can be determined, "the token MUST be considered invalid" | reported: missing-type error at the token's path | 02 F02.3 | Error kind | `Spec_5_2_2_TokenWithoutTypeIsReported` |
| 5.2.2-3 | 5.2.2 | MUST NOT | "Tools MUST NOT attempt to guess the type of a token by inspecting the contents of its value" | enforced | 02 F02.3 | Error kind | `Spec_5_2_2_NumberLikeValueWithoutTypeIsNotGuessed` |
| 5.2.2-4 | 5.2.2 | MUST | `$type` "MUST be a plain JSON string" naming a type defined by the spec; "case-sensitive" | non-string: reported error; unknown or non-standard string (`boolean`, `string`, `Number`, `vendor.thing`): kept raw (decided), warning DECIDED (A29), error under `Strict` | 02 F02.3; 18 | Error kind; Round trip | `Spec_5_2_2_NonStringTypeIsReported`, `Spec_5_2_2_TypeIsCaseSensitive`, `Spec_5_2_2_UnknownTypeKeptRawAndRejectedUnderStrict` |
| 5.2.3-1 | 5.2.3 | MAY | `$extensions` is an object where tools MAY add data | enforced: exposed raw, never interpreted | 02 F02.2 | Resolution | `Spec_5_2_3_ExtensionsExposedRaw` |
| 5.2.3-2 | 5.2.3 | MUST | "each tool MUST use a vendor-specific key" | enforced by never writing extension data of its own | 03 | Edit before/after | `Spec_5_2_3_EditsNeverAddExtensionData` |
| 5.2.3-3 | 5.2.3 | MAY | The vendor key's value "MAY be any valid JSON data" | enforced: any JSON value kept byte for byte | 02; 03 F03.1 | Round trip | `Spec_5_2_3_AnyJsonExtensionValueRoundTrips` |
| 5.2.3-4 | 5.2.3 | SHOULD | Keys "SHOULD be chosen such that they avoid the likelihood of a naming clash" (reverse domain notation recommended) | out of scope: author guidance; keys are not checked | none | None | None (not checked, by design) |
| 5.2.3-5 | 5.2.3 | MUST | "Tools that process design token files MUST preserve any extension data they do not themselves understand" | enforced: byte-identical save; value edits never touch `$extensions` text | 03 F03.1, F03.2 | Round trip; Edit before/after | `Spec_5_2_3_UnknownExtensionsPreservedOnSave`, `Spec_5_2_3_ValueEditKeepsExtensionsBytes` |
| 5.2.3-6 | 5.2.3 | MUST | Tool B "MUST include the original tool A extension data whenever it saves a new design token file containing that token" | enforced: a move or copy into another document (and a new document) carries the token's `$extensions` text | 03 F03.7, F03.9 | Edit before/after | `Spec_5_2_3_MovedTokenKeepsExtensions` |
| 5.2.3-7 | 5.2.3 | SHOULD | Extension data limited to "optional meta-data that is not crucial to understanding that token's value" | enforced on the reading side: `$extensions` never changes a resolved value (for example Terrazzo's `$extensions.mode` is ignored) | 02 | Resolution | `Spec_5_2_3_ExtensionsNeverChangeResolvedValue` |
| 5.2.4-1 | 5.2.4 | MAY | `$deprecated` "MAY be used to mark a token as deprecated": `true`, a string reason, or `false` | enforced: exposed; any other JSON type reported (DECIDED, A21) | 02 F02.2 | Resolution; Error kind | `Spec_5_2_4_DeprecatedBooleanAndStringExposed`, `Spec_5_2_4_DeprecatedNumberIsReported` |
| 5.2.4-2 | 5.2.4 | MAY | "Tool makers MAY augment the string when it contains aliases" | out of scope: the string is kept verbatim and is not a reference, so a rename does not rewrite it | 02; 03 F03.7 | Edit before/after | `Spec_5_2_4_AliasTextInDeprecatedIsNotRewrittenOnRename` |

### Section 6: Groups

| ID | Sec | Kw | Rule | v1 behavior | Phase | Test kind | Proposed tests |
|---|---|---|---|---|---|---|---|
| 6-1 | 6 | SHOULD NOT | Groups are arbitrary; "tools SHOULD NOT use them to infer the type or purpose of design tokens" | enforced: only `$type` inherits; group names never matter | 02 F02.3 | Error kind | `Spec_6_GroupNameDoesNotInferType` |
| 6.1-1 | 6.1 | (none) | "A group is identified as a JSON object that does NOT contain a $value property" | enforced; the document root is a group (DECIDED, A20) | 02 F02.2 | Resolution | `Spec_6_1_ObjectWithoutValueIsGroup` |
| 6.1-2 | 6.1 | MAY | Groups MAY contain child tokens, nested groups and `$` group properties | enforced | 02 F02.2 | Resolution | `Spec_6_1_GroupHoldsTokensGroupsAndProperties` |
| 6.1-3 | 6.1 | MUST | An object with both `$value` and child tokens or groups is invalid; "Tools MUST report this as an error" | reported: error; the object is a token without a resolved value, its children are not listed, all text is kept (DECIDED, A21); adding a child to a token is refused | 02 F02.2; 03 F03.5 | Error kind; Edit before/after | `Spec_6_1_ValueAndChildrenIsReported`, `Spec_6_1_AddChildToTokenIsRefused` |
| 6.2-1 | 6.2 | MAY | "Groups MAY contain a root token" named `$root` | enforced: the path keeps the `$root` segment; `$root` inherits the `$type` of the group that holds it | 02 F02.6 | Resolution | `Spec_6_2_RootTokenResolves`, `Spec_6_2_RootTokenInheritsGroupType` |
| 6.3-1 | 6.3 | MAY | "Groups MAY include" `$description`, `$type`, `$extends`, `$deprecated`, `$extensions` | enforced | 02 F02.2, F02.3 | Resolution | `Spec_6_3_GroupPropertiesAreExposed`, `Spec_6_3_GroupTypeAppliesToNestedGroups` |
| 6.3-2 | 6.3 | MAY | Table: group `$extensions` are where "tools MAY add proprietary data" | enforced: kept and round-trips | 02; 03 F03.1 | Round trip | covered by 6.3.2-1 |
| 6.3.1-1 | 6.3.1 | MAY | Group `$deprecated` "extends to all child tokens within the group unless explicitly overridden" | enforced (exposure only, never interpreted) | 02 F02.2 | Resolution | `Spec_6_3_1_GroupDeprecationCascadesUnlessOverridden` |
| 6.3.2-1 | 6.3.2 | MAY | "Groups MAY include an optional $extensions property" | enforced: kept and round-trips | 02; 03 F03.1 | Round trip | `Spec_6_3_2_GroupExtensionsRoundTrip` |
| 6.3.2-2 | 6.3.2 | MAY | "tools MAY add proprietary ... data" there | enforced (as 6.3.2-1) | 02; 03 | Round trip | covered by 6.3.2-1 |
| 6.3.2-3 | 6.3.2 | MUST | "Each tool MUST use a vendor-specific key" | enforced by never writing extension data | 03 | Edit before/after | covered by 5.2.3-2 |
| 6.3.2-4 | 6.3.2 | MAY | The value "MAY be any valid JSON data" | enforced | 02; 03 | Round trip | covered by 5.2.3-3 |
| 6.4-1 | 6.4 | MAY | "Groups MAY include an optional $extends property to inherit tokens and properties from another group" | enforced | 02 F02.6 | Resolution | `Spec_6_4_ExtendsInheritsTokensAndProperties` |
| 6.4-2 | 6.4 | MUST NOT | "$extends MUST NOT reference a token" | reported: extends-target-not-group error | 02 F02.6 | Error kind | `Spec_6_4_ExtendsToTokenIsReported` |
| 6.4.2-1 | 6.4.2, 6.4.3 | (none) | Copy the target tokens and properties, replace at the same path, add new paths; "Complete replacement: When overriding, the entire token definition is replaced (not merged property-by-property)" | enforced (DECIDED, A10 to A13) | 02 F02.6 | Resolution | `Spec_6_4_3_LocalTokenReplacesInheritedTokenWhole`, `Spec_6_4_3_NestedGroupsDeepMerge`, `Spec_6_4_2_ExtendingGroupInheritsTargetType` |
| 6.4.4-1 | 6.4.4 | MUST NOT | "Groups MUST NOT create circular inheritance chains" (Examples 16, 17) | reported: circular-extends error on every group in the cycle (DECIDED for ancestor and descendant targets, A14) | 02 F02.6 | Error kind | `Spec_6_4_4_CircularExtendsIsReported`, `Spec_6_4_4_ExtendingAncestorIsCircular`, `Spec_6_4_4_SiblingsMayExtendSameGroup` |
| 6.4.6-1 | 6.4.6 | MUST | "Tools MUST implement the same error detection and reporting patterns used by JSON Schema validators for $ref resolution" (unresolvable, non-group target, circular, constraint violations) | reported: missing-target, not-a-group and circular errors; "constraint violations" read as type errors of merged tokens (DECIDED, A25) | 02 F02.6 | Error kind | `Spec_6_4_6_ExtendsMissingTargetIsReported` |
| 6.4.7-1 | 6.4.7 | MAY | Tools MAY transform to `$ref`, implement natively, or use a hybrid | enforced: native implementation; no JSON Schema library (no dependencies allowed) | 02 | None | None (design choice; behavior covered by 6.4.2-1) |
| 6.4.7-2 | 6.4.7 | MUST | "the semantic behavior MUST be equivalent to JSON Schema $ref as specified in JSON Schema 2020-12 or later" | enforced through the user-visible merge rule of 6.4.8 (A11) | 02 F02.6 | Resolution | covered by 6.4.2-1 and 6.4.8-2 |
| 6.4.8-1 | 6.4.8 | MAY | Transform, direct or hybrid approach | as 6.4.7-1 | 02 | None | None (design choice) |
| 6.4.8-2 | 6.4.8 | MUST | "the user-visible behavior MUST match the deep merge semantics described in this specification" | enforced (A11) | 02 F02.6 | Resolution | `Spec_6_4_8_MergeMatchesSpecExamples14And15` |
| 6.5-1 | 6.5 | MAY | "Groups MAY be empty" | enforced: loads with no error and round-trips | 02; 03 F03.1 | Resolution; Round trip | `Spec_6_5_EmptyGroupIsValid` |
| 6.5-2 | 6.5 | SHOULD | "Tools SHOULD provide clear error messages when an object appears to be an incomplete token rather than an intentional empty group" | reported as a warning (DECIDED, A23) | 02 F02.9 | Error kind | `Spec_6_5_IncompleteTokenRaisesWarning` |
| 6.6-1 | 6.6 | MAY | "tools MAY also support JSON Pointer notation" | enforced as a MUST (A04) | 02 F02.5 | Resolution | covered by 6.6.2-1 |
| 6.6.2-1 | 6.6.2 | MUST | "Tools MUST support JSON Pointer references as defined by [rfc6901], using the $ref property" (Example 21: `"alias": { "$ref": "#/base" }`) | enforced; syntax, scope, placement and targets DECIDED (A06, A07) | 02 F02.5 | Resolution | `Spec_6_6_2_RefToWholeTokenResolves` |
| 6.7.1-1 | 6.7.1 | MUST | "tools MUST follow this resolution order": local tokens, root tokens, extended tokens, nested groups | enforced as precedence and listing order (DECIDED, A24) | 02 F02.6 | Resolution | `Spec_6_7_1_LocalTokenWinsOverInherited`, `Spec_6_7_1_InheritedTokensListedAfterLocalMembers` |
| 6.7.2-1 | 6.7.2 | (none) | Paths join names with `.`; "The reserved token name $root is included in the path" | enforced | 02 F02.2, F02.6 | Resolution | `Spec_6_7_2_RootTokenPathIncludesRootSegment` |
| 6.7.3-1 | 6.7.3 | (none) | Type precedence: explicit `$type`, then the resolved group `$type` "(after extension resolution)", then parent groups, else invalid | enforced, combined with the alias step of section 5.2.2 (A05) | 02 F02.3 | Resolution | `Spec_6_7_3_ExtendedGroupTypeApplies` |
| 6.7.4-1 | 6.7.4 | MUST | "Tools MUST detect and throw an error on circular references" in aliases, `$extends` and `$ref` | reported as `TokenError`, never an exception (A28) | 02 F02.4, F02.5, F02.6 | Error kind | `Spec_6_7_4_CircularAliasIsReported`, `Spec_6_7_4_CircularRefIsReported`, `Spec_6_7_4_MixedAliasAndRefCycleIsReported` |
| 6.7.4-2 | 6.7.4 | SHOULD | "Tools SHOULD implement the same algorithms used by JSON Schema validators for cycle detection" | enforced in effect: iterative detection over the reference graph, no recursion depth limit | 02 F02.4; 13 F13.2 | Error kind | `Spec_6_7_4_LongChainDoesNotOverflowStack` |
| 6.7.4-3 | 6.7.4 | MUST | Example 23 (`a` extends `b` extends `c` extends `a`): "Tools MUST report this as an error affecting groups a, b, and c" | reported: one error per group in the cycle | 02 F02.6 | Error kind | `Spec_6_7_4_ExtendsCycleReportsEveryGroup` |
| 6.8-1 | 6.8 | MUST | "MUST continue to support existing group syntax" | enforced | 02 | Resolution | `Spec_6_8_PlainNestedGroupsLoad` |
| 6.8-2 | 6.8 | SHOULD | "SHOULD provide warnings for deprecated patterns" | out of scope in v1 (the spec defines no pattern); Phase 10 warns on pre-2025.10 string forms (DECIDED, A27) | 10 | Error kind | `Spec_6_8_LegacyStringColorRaisesWarning` (Phase 10) |
| 6.8-3 | 6.8 | MAY | "MAY implement new features incrementally" | enforced (phased plan) | all | None | None (process, not behavior) |
| 6.8-4 | 6.8 | MUST | "MUST validate that token names do not conflict with reserved properties" | reported: a reserved name used as a token or group (for example `"$description": { "$value": 1, "$type": "number" }`) is an error | 02 F02.2 | Error kind | `Spec_6_8_ReservedNameUsedAsTokenIsReported` |
| 6.10.2-1 | 6.10.2 | MAY | GUI tools MAY show groups as progressive disclosure (a tree) | out of scope for the core; Phase 04 editor tree | 04 | None in core | Phase 04 UI test (suggested) |
| 6.10.3-1 | 6.10.3 | MAY | "translation tools MAY need to export design tokens in a uniquely identifiable way" | out of scope (not a translation tool) | 09 | None | None (non-goal) |
| 6.10.3-2 | 6.10.3 | SHOULD | Translation tools SHOULD use token paths, which are unique within a file | out of scope for the core; the Phase 09 generator derives names from full paths | 09 | Resolution (generator) | `Spec_6_10_3_GeneratedNamesDeriveFromFullPath` (Phase 09) |

### Section 7: Aliases / References

| ID | Sec | Kw | Rule | v1 behavior | Phase | Test kind | Proposed tests |
|---|---|---|---|---|---|---|---|
| 7.1.1-1 | 7.1.1 | (none) | Curly-brace syntax "always resolves to the $value property of the target token"; it "can ONLY target complete tokens" | enforced (A15, A16, A17) | 02 F02.4 | Resolution; Error kind | `Spec_7_1_1_AliasResolvesToTargetValue`, `Spec_7_1_1_AliasToGroupIsReported`, `Spec_7_1_1_AliasIntoValuePropertyIsReported` |
| 7.1.2-1 | 7.1.2 | MUST | "tokens MUST support JSON Pointer notation ... using the $ref property" (Example 32: `$ref` beside `$type`, no `$value`) | enforced (DECIDED placement, A07) | 02 F02.5 | Resolution | `Spec_7_1_2_RefInPlaceOfValueResolves` |
| 7.1.2-2 | 7.1.2 | MUST | "Tools implementing this specification MUST support JSON Pointer syntax" | enforced | 02 F02.5 | Resolution | `Spec_7_1_2_RefToColorComponentYieldsNumber` |
| 7.2-1 | 7.2 | MUST | "When a tool needs the actual value of a token it MUST resolve the reference" | enforced | 02 F02.8 | Resolution | `Spec_7_2_AccessorReturnsResolvedValue` |
| 7.2-2 | 7.2 | SHOULD | "Tools SHOULD preserve references and therefore only resolve them whenever the actual value needs to be retrieved" | enforced: alias and `$ref` text stay in the document and are saved; resolved values live in a separate snapshot | 02; 03 F03.1 | Round trip | `Spec_7_2_AliasTextPreservedOnSave` |
| 7.2-3 | 7.2 | SHOULD | Changes to a referenced token "SHOULD be reflected wherever those aliases are being used" | enforced: edits and reloads re-resolve, and aliases of a changed token raise change events too | 07 F07.2, F07.5 | Change event | `Spec_7_2_EditingTargetChangesAliasValueAndRaisesEvent` |
| 7.2.2-1 | 7.2.2 | MAY | "Aliases MAY reference other aliases" | enforced | 02 F02.4 | Resolution | `Spec_7_2_2_AliasToAliasResolves` |
| 7.2.2-2 | 7.2.2 | MUST | "tools MUST follow each reference until they find a token with an explicit value" | enforced | 02 F02.4 | Resolution | `Spec_7_2_2_ThreeStepChainResolves` |
| 7.2.3-1 | 7.2.3 | MUST NOT | "References MUST NOT be circular" | reported | 02 F02.4 | Error kind | `Spec_7_2_3_SelfReferenceIsReported` |
| 7.2.3-2 | 7.2.3 | SHOULD | Values in a cycle are unknown; "an appropriate error or warning message SHOULD be displayed" | reported: no token in the cycle has a value; after a reload, handles keep their last good value | 02 F02.4; 07 | Error kind | `Spec_7_2_3_CycleTokensHaveNoValue` |
| 7.2.3-3 | 7.2.3 | MUST | "Tools MUST detect and report this as an error affecting all tokens in the circular chain" | reported: one error per token in the cycle (DECIDED for tokens leading into a cycle, A26) | 02 F02.4 | Error kind | `Spec_7_2_3_CycleReportsEveryTokenInChain` |
| 7.4.1-1 | 7.4.1 | (none) | Pointer construction: `#/` root, `/` separators, numeric array indices, `~` written `~0` and `/` written `~1` | enforced (DECIDED details, A06) | 02 F02.5 | Resolution; Error kind | `Spec_7_4_1_PointerEscapesResolve`, `Spec_7_4_1_PointerArrayIndexResolves`, `Spec_7_4_1_InvalidTildeEscapeIsReported` |
| 7.4.5-1 | 7.4.5 | MUST (list) | Report "Invalid syntax: Malformed curly braces or JSON Pointer syntax" | reported: invalid-reference error | 02 F02.4, F02.5 | Error kind | `Spec_7_4_5_MalformedAliasIsReported`, `Spec_7_4_5_MalformedPointerIsReported` |
| 7.4.5-2 | 7.4.5 | MUST (list) | Report "Unresolvable paths" | reported: missing-target error at the referring path | 02 F02.4, F02.5 | Error kind | `Spec_7_4_5_MissingAliasTargetIsReported`, `Spec_7_4_5_MissingPointerTargetIsReported` |
| 7.4.5-3 | 7.4.5 | MUST (list) | Report "Invalid token references: Curly brace syntax targeting non-tokens" | reported | 02 F02.4 | Error kind | `Spec_7_4_5_AliasToGroupIsReported` |
| 7.4.5-4 | 7.4.5 | MUST (list) | Report "Circular references" | reported | 02 | Error kind | covered by 6.7.4-1 and 7.2.3-3 |
| 7.4.5-5 | 7.4.5 | MUST (list) | Report "Type mismatches: Referenced value incompatible with expected type" | reported: an explicit `$type` different from the target type (compared by name, any type), and a non-number value reaching a `number` token; value shapes of other types in Phase 10 | 02 F02.4, F02.7; 10 | Error kind | `Spec_7_4_5_AliasTypeMismatchIsReported`, `Spec_7_4_5_RefYieldingStringForNumberIsReported` |
| 7.5.1-1 | 7.5.1 | MUST (list) | "Support curly brace syntax as the primary reference mechanism for token-to-token references" | enforced | 02 F02.4 | Resolution | covered by 7.1.1-1 |
| 7.5.1-2 | 7.5.1 | MUST (list) | "Support JSON Pointer syntax for document-level references and property access" | enforced (A06, A07) | 02 F02.5 | Resolution | covered by 7.1.2-1, 7.1.2-2 |
| 7.5.1-3 | 7.5.1 | MUST (list) | "Validate reference targets" | reported | 02 | Error kind | covered by 7.4.5-2, 7.4.5-3 |
| 7.5.1-4 | 7.5.1 | MUST (list) | "Resolve references according to the resolution algorithms defined in this specification" | enforced | 02 | Resolution | `Spec_7_5_1_PointerAndAliasToSameValueAgree` |
| 7.5.1-5 | 7.5.1 | MUST (list) | "Detect circular references before attempting resolution" | enforced: cycles are found on the reference graph before any value is read | 02 F02.4, F02.5 | Error kind | `Spec_7_5_1_CycleDetectedBeforeResolution` |
| 7.5.1-6 | 7.5.1 | MUST (list) | "Preserve references in memory/storage and resolve only when values are needed" | enforced (as 7.2-2) | 02; 03 | Round trip | `Spec_7_5_1_RefTextPreservedOnSave` |
| 7.5.1-7 | 7.5.1 | MUST (list) | "Propagate changes from referenced tokens to all aliases" | enforced: reloads and in-process edits re-resolve (Phase 07); renames rewrite alias text (Phase 03) | 03 F03.7; 07 F07.3, F07.5 | Change event; Edit before/after | `Spec_7_5_1_ReloadPropagatesToAliases`, `Spec_7_5_1_RenameRewritesAliases` |
| 7.5.2-1 | 7.5.2 | (none) | `{ambiguous.data.0}` is an error: "curly braces cannot access array indices" | enforced | 02 F02.4 | Error kind | `Spec_7_5_2_AliasCannotIndexArray` |
| 7.5.3-1 | 7.5.3 | MUST (list) | Report "Invalid reference syntax" | reported | 02 | Error kind | covered by 7.4.5-1 |
| 7.5.3-2 | 7.5.3 | MUST (list) | Report "Unresolvable references" | reported | 02 | Error kind | covered by 7.4.5-2 |
| 7.5.3-3 | 7.5.3 | MUST (list) | Report "Circular references" | reported | 02 | Error kind | covered by 6.7.4-1 |
| 7.5.3-4 | 7.5.3 | MUST (list) | Report "Type mismatches: Referenced property type incompatible with token type" | reported (as 7.4.5-5) | 02; 10 | Error kind | covered by 7.4.5-5 |
| 7.5.3-5 | 7.5.3 | MUST (list) | Report "Invalid property paths: Attempting to reference non-existent properties" | reported: missing-target error | 02 F02.5 | Error kind | `Spec_7_5_3_PointerToMissingPropertyIsReported` |

### Section 8: Types

Rows "type name" (`$type` "MUST be set to the string" X) are enforced in Phase 02 as exact, case-sensitive type-name matching and share one test, `Spec_8_TypeNamesMatchExactly`. Value rules for every type except `number` are **kept raw** in v1 and validated in Phase 10; their v1 test is a round trip proving the raw text is untouched (`Spec_8_RawTypedValuesRoundTrip`, one fixture holding every official type), and the Phase 10 tests named below.

| ID | Sec | Kw | Rule | v1 behavior | Phase | Test kind | Proposed tests |
|---|---|---|---|---|---|---|---|
| 8-1 | 8 | MAY | Translation tools may convert or format tokens by type | out of scope | none | None | None (non-goal) |
| 8-2 | 8 | MAY | Design tools may offer type-specific inputs (color picker, slider) | out of scope for the core; Phase 04 and Phase 19 editors | 04; 19 | None in core | None |
| 8-3 | 8 | MAY | Style guide generators may preview tokens by type | out of scope | none | None | None (non-goal) |
| 8-4 | 8 | MUST | "every design token MUST use one of these types" | other types (Terrazzo `boolean` and `string`, vendor types) are read, kept raw and written back (decided); warning DECIDED (A29); error under `Strict` | 02 F02.3; 18 | Error kind; Round trip | `Spec_8_NonStandardTypeKeptRawWithWarning`, `Spec_8_NonStandardTypeRejectedUnderStrict`, `Spec_8_TerrazzoBooleanTokenRoundTrips` |
| 8-5 | 8 | MUST | "that token's value MUST then follow rules and syntax for the chosen type" | `number`: enforced; other types: kept raw until Phase 10 (any v1 shape check is T02.7.3, A22) | 02 F02.7; 10 | Error kind | `Spec_8_NumberTokenWithStringValueIsReported` |
| 8-6 | 8 | MUST | "If no explicit type has been set for a token, tools MUST consider the token invalid and not attempt to infer any other type from the value" (read together with inheritance and aliases, as 8 itself allows) | reported (as 5.2.2-2, 5.2.2-3) | 02 F02.3 | Error kind | covered by 5.2.2-2, 5.2.2-3 |
| 8-7 | 8 | SHOULD | Explicit type but non-matching value: the token is invalid and "an appropriate error SHOULD be displayed" | reported for `number` in v1; other types in Phase 10 | 02 F02.7; 10 | Error kind | `Spec_8_NumberTokenWithObjectValueIsReported` |
| 8.1-1 | 8.1 | (none) | Color: "see the Color module" (a separate document with its own rules) | kept raw; the Color Module needs its own matrix when Phase 10 starts F10.3 | 10 F10.3 | Round trip (v1) | `Spec_8_1_ColorRawTextPreserved` |
| 8.2-1 | 8.2 | MUST | dimension: type name | enforced (type name) | 02 F02.3 | Resolution | `Spec_8_TypeNamesMatchExactly` |
| 8.2-2 | 8.2 | MUST | dimension value is an object with a numeric `value` and `unit` `px` or `rem`; unit required even when the value is 0 (8.2.1) | kept raw | 10 F10.1 | Error kind (Phase 10) | `Spec_8_2_DimensionWithEmUnitIsReported`, `Spec_8_2_1_ZeroWithoutUnitIsReported` |
| 8.2.1-1 | 8.2.1 | SHOULD | Translation tools convert `px` to platform units (dp, pt) | out of scope | none | None | None (non-goal) |
| 8.2.1-2 | 8.2.1 | MAY | The default font size behind `rem` may be user-configurable | out of scope | none | None | None (non-goal) |
| 8.2.1-3 | 8.2.1 | MAY | Translation tools may convert `rem` to `px` lossily | out of scope: a Phase 10 accessor returns value and unit and never converts | 10 F10.1 | Resolution (Phase 10) | `Spec_8_2_1_RemIsNotConvertedToPx` |
| 8.3-1 | 8.3 | MUST | fontFamily: type name | enforced (type name) | 02 F02.3 | Resolution | `Spec_8_TypeNamesMatchExactly` |
| 8.3-2 | 8.3 | MUST | fontFamily value is a string or an array of strings | kept raw | 10 F10.8 | Error kind (Phase 10) | `Spec_8_3_FontFamilyArrayWithNumberIsReported` |
| 8.4-1 | 8.4 | MUST | fontWeight: type name | enforced (type name) | 02 F02.3 | Resolution | `Spec_8_TypeNamesMatchExactly` |
| 8.4-2 | 8.4 | MUST | fontWeight numbers outside [1, 1000] and any other strings, "including ones that differ only in case, are invalid and MUST be rejected" | kept raw | 10 F10.7 | Error kind (Phase 10) | `Spec_8_4_FontWeightCaseVariantIsRejected`, `Spec_8_4_FontWeightOutOfRangeIsRejected` |
| 8.5-1 | 8.5 | MUST | duration: type name | enforced (type name) | 02 F02.3 | Resolution | `Spec_8_TypeNamesMatchExactly` |
| 8.5-2 | 8.5 | MUST | duration value is an object with a numeric `value` and unit `ms` or `s` | kept raw | 10 F10.2 | Error kind (Phase 10) | `Spec_8_5_DurationWithMinutesUnitIsReported` |
| 8.6-1 | 8.6 | MUST | cubicBezier: type name | enforced (type name) | 02 F02.3 | Resolution | `Spec_8_TypeNamesMatchExactly` |
| 8.6-2 | 8.6 | MUST | cubicBezier value is an array of four numbers; x coordinates in [0, 1] | kept raw | 10 F10.9 | Error kind (Phase 10) | `Spec_8_6_CubicBezierXOutOfRangeIsReported` |
| 8.7-1 | 8.7 | MUST | number: type name | enforced (type name) | 02 F02.3 | Resolution | `Spec_8_TypeNamesMatchExactly` |
| 8.7-2 | 8.7 | MUST | "The value MUST be a JSON number value" | enforced; range and precision DECIDED (A30) | 02 F02.7 | Resolution; Error kind; Round trip | `Spec_8_7_NumberValuesResolve`, `Spec_8_7_NumberWithStringValueIsReported`, `Spec_8_7_NumberFormattingRoundTrips` |

Section 8.8 is non-normative ("This section is non-normative") and has no rows.

### Section 9: Composite types

All composite value rules are **kept raw** in v1 and validated in Phase 10 (F10.4), in the order the owner fixed: `strokeStyle`, `border`, `transition`, `shadow`, `gradient`, `typography`. In v1 the composite references inside raw values are recorded (T02.4.3) so a rename can rewrite them; that is the one composite behavior tested before Phase 10. Type-name rows share `Spec_8_TypeNamesMatchExactly`.

| ID | Sec | Kw | Rule | v1 behavior | Phase | Test kind | Proposed tests |
|---|---|---|---|---|---|---|---|
| 9-1 | 9 | (none) | Composite sub-values "may be explicit values ... or references to other design tokens that have the sub-value's type" | kept raw; references at sub-value positions recorded for rename (A18) | 02 F02.4; 03 F03.7; 10 F10.4 | Edit before/after | `Spec_9_CompositeSubValueAliasRewrittenOnRename` |
| 9.1-1 | 9.1 | (none) | Array aliasing: references in arrays resolve to single values; no flattening | kept raw (A19) | 10 F10.4 | Resolution (Phase 10) | `Spec_9_1_ArrayElementReferenceIsNotFlattened` |
| 9.2-1 | 9.2 | MUST NOT | "tools MUST NOT try to infer any special meaning or typing of tokens based on a group they happen to be in" | enforced | 02 F02.3 | Error kind | `Spec_9_2_GroupShapedLikeShadowIsNotAShadow` |
| 9.2-2 | 9.2 | MAY | "Tools MAY provide specialized functionality for composite tokens" | out of scope in v1; Phase 10 typed accessors, Phase 19 editor | 10; 19 | None | None |
| 9.2-3 | 9.2 | (none) | "Adding additional sub-values or setting values that don't have the correct type make the composite token invalid" | kept raw | 10 F10.4 | Error kind (Phase 10) | `Spec_9_2_CompositeWithExtraSubValueIsReported` |
| 9.3-1 | 9.3 | MUST | strokeStyle: type name | enforced (type name) | 02 F02.3 | Resolution | `Spec_8_TypeNamesMatchExactly` |
| 9.3-2 | 9.3 | MUST | strokeStyle value is a string or an object | kept raw | 10 F10.4 | Error kind (Phase 10) | `Spec_9_3_StrokeStyleNumberIsReported` |
| 9.3.1-1 | 9.3.1 | MUST | String value is one of `solid`, `dashed`, `dotted`, `double`, `groove`, `ridge`, `outset`, `inset` | kept raw | 10 F10.4 | Error kind (Phase 10) | `Spec_9_3_1_UnknownStrokeKeywordIsReported` |
| 9.3.2-1 | 9.3.2 | MUST | Object value has `dashArray` (dimensions or dimension references) and `lineCap` (`round`, `butt`, `square`) | kept raw | 10 F10.4 | Error kind (Phase 10) | `Spec_9_3_2_StrokeObjectMissingLineCapIsReported` |
| 9.3.3-1 | 9.3.3 | MAY | Fallbacks tools may use when rendering | out of scope (rendering and export) | none | None | None (non-goal) |
| 9.4-1 | 9.4 | MUST | border: type name | enforced (type name) | 02 F02.3 | Resolution | `Spec_8_TypeNamesMatchExactly` |
| 9.4-2 | 9.4 | MUST | border value is an object with `color`, `width`, `style` | kept raw | 10 F10.4 | Error kind (Phase 10) | `Spec_9_4_BorderMissingStyleIsReported` |
| 9.4-3 | 9.4 | MUST | `color` is a color value or a color-token reference | kept raw | 10 F10.4 | Error kind (Phase 10) | `Spec_9_4_BorderColorReferenceToDimensionIsReported` |
| 9.4-4 | 9.4 | MUST | `width` is a dimension value or reference | kept raw | 10 F10.4 | Error kind (Phase 10) | `Spec_9_4_BorderWidthNumberIsReported` |
| 9.4-5 | 9.4 | MUST | `style` is a stroke style value or reference | kept raw | 10 F10.4 | Error kind (Phase 10) | `Spec_9_4_BorderStyleUnknownKeywordIsReported` |
| 9.5-1 | 9.5 | MUST | transition: type name | enforced (type name) | 02 F02.3 | Resolution | `Spec_8_TypeNamesMatchExactly` |
| 9.5-2 | 9.5 | MUST | transition value is an object with `duration`, `delay`, `timingFunction` | kept raw | 10 F10.4 | Error kind (Phase 10) | `Spec_9_5_TransitionMissingDelayIsReported` |
| 9.5-3 | 9.5 | MUST | `duration` is a duration value or reference | kept raw | 10 F10.4 | Error kind (Phase 10) | `Spec_9_5_TransitionDurationDimensionIsReported` |
| 9.5-4 | 9.5 | MUST | `delay` is a duration value or reference | kept raw | 10 F10.4 | Error kind (Phase 10) | `Spec_9_5_TransitionDelayNumberIsReported` |
| 9.5-5 | 9.5 | MUST | `timingFunction` is a cubic Bezier value or reference | kept raw | 10 F10.4 | Error kind (Phase 10) | `Spec_9_5_TransitionTimingFunctionThreeNumbersIsReported` |
| 9.6-1 | 9.6 | MUST | shadow: type name | enforced (type name) | 02 F02.3 | Resolution | `Spec_8_TypeNamesMatchExactly` |
| 9.6-2 | 9.6 | MUST | shadow value is a single shadow object or an array of shadow objects and shadow-token references (no flattening) | kept raw (A19) | 10 F10.4 | Error kind (Phase 10) | `Spec_9_6_ShadowStringIsReported` |
| 9.6-3 | 9.6 | MUST | "Each shadow object (whether explicit or referenced) MUST have" `color`, `offsetX`, `offsetY`, `blur`, `spread` (`inset` optional) | kept raw | 10 F10.4 | Error kind (Phase 10) | `Spec_9_6_ShadowMissingSpreadIsReported` |
| 9.6-4 | 9.6 | MUST | `color` is a color value or reference | kept raw | 10 F10.4 | Error kind (Phase 10) | `Spec_9_6_ShadowColorDimensionIsReported` |
| 9.6-5 | 9.6 | MUST | `offsetX` is a dimension value or reference | kept raw | 10 F10.4 | Error kind (Phase 10) | `Spec_9_6_ShadowOffsetXNumberIsReported` |
| 9.6-6 | 9.6 | MUST | `offsetY` is a dimension value or reference | kept raw | 10 F10.4 | Error kind (Phase 10) | `Spec_9_6_ShadowOffsetYNumberIsReported` |
| 9.6-7 | 9.6 | MUST | `blur` is a dimension value or reference | kept raw | 10 F10.4 | Error kind (Phase 10) | `Spec_9_6_ShadowBlurNumberIsReported` |
| 9.6-8 | 9.6 | MUST | `spread` is a dimension value or reference | kept raw | 10 F10.4 | Error kind (Phase 10) | `Spec_9_6_ShadowSpreadNumberIsReported` |
| 9.7-1 | 9.7 | MUST | gradient: type name | enforced (type name) | 02 F02.3 | Resolution | `Spec_8_TypeNamesMatchExactly` |
| 9.7-2 | 9.7 | MUST | gradient value is an array of gradient stop objects and gradient-token references (no flattening) | kept raw (A19) | 10 F10.4 | Error kind (Phase 10) | `Spec_9_7_GradientObjectValueIsReported` |
| 9.7-3 | 9.7 | MUST | "Each gradient stop object (whether explicit or referenced) MUST have" `color` and `position` | kept raw | 10 F10.4 | Error kind (Phase 10) | `Spec_9_7_GradientStopMissingPositionIsReported` |
| 9.7-4 | 9.7 | MUST | Stop `color` is a color value or reference | kept raw | 10 F10.4 | Error kind (Phase 10) | `Spec_9_7_GradientStopColorNumberIsReported` |
| 9.7-5 | 9.7 | MUST | Stop `position` is a number or a number-token reference | kept raw | 10 F10.4 | Error kind (Phase 10) | `Spec_9_7_GradientStopPositionDimensionIsReported` |
| 9.7-6 | 9.7 | MUST | A position outside [0, 1] "MUST be considered as if it were clamped" | kept raw (the raw lookup always returns the source text); the Phase 10 typed accessor returns the clamped value | 10 F10.4 | Resolution (Phase 10) | `Spec_9_7_GradientPositionIsClamped` |
| 9.8-1 | 9.8 | MUST | typography: type name | enforced (type name) | 02 F02.3 | Resolution | `Spec_8_TypeNamesMatchExactly` |
| 9.8-2 | 9.8 | MUST | typography value is an object with `fontFamily`, `fontSize`, `fontWeight`, `letterSpacing`, `lineHeight` | kept raw | 10 F10.4 | Error kind (Phase 10) | `Spec_9_8_TypographyMissingLineHeightIsReported` |
| 9.8-3 | 9.8 | MUST | `fontFamily` is a font family value or reference | kept raw | 10 F10.4 | Error kind (Phase 10) | `Spec_9_8_TypographyFontFamilyNumberIsReported` |
| 9.8-4 | 9.8 | MUST | `fontSize` is a dimension value or reference | kept raw | 10 F10.4 | Error kind (Phase 10) | `Spec_9_8_TypographyFontSizeNumberIsReported` |
| 9.8-5 | 9.8 | MUST | `fontWeight` is a font weight value or reference | kept raw | 10 F10.4 | Error kind (Phase 10) | `Spec_9_8_TypographyFontWeightCaseVariantIsReported` |
| 9.8-6 | 9.8 | MUST | `letterSpacing` is a dimension value or reference | kept raw | 10 F10.4 | Error kind (Phase 10) | `Spec_9_8_TypographyLetterSpacingNumberIsReported` |
| 9.8-7 | 9.8 | MUST | `lineHeight` is a number value or number-token reference | kept raw | 10 F10.4 | Error kind (Phase 10) | `Spec_9_8_TypographyLineHeightDimensionIsReported` |
| 9.8-8 | 9.8 | SHOULD | "The number SHOULD be interpreted as a multiplier of the fontSize" | out of scope: interpretation belongs to consumers; Phase 10 documents it on the accessor | 10 F10.4 | None | None (interpretation, not behavior) |

### Row counts

| Keyword | Rows | Occurrences in sections 4 to 9 |
|---|---|---|
| MUST | 92 (75 sentence rows plus 17 "MUST (list)" bullet rows) | 78 (the 3 list-introducing sentences are the 17 bullet rows) |
| MUST NOT | 7 | 7 |
| SHOULD | 15 | 15 |
| SHOULD NOT | 1 | 1 |
| MAY | 38 | 38 |
| (none), normative text without a keyword | 14 | not counted |
| **Total rows** | **167** | |

Rows are one per keyword occurrence, except that three list sentences ("Tools MUST report errors for:" in 7.4.5 and 7.5.3, "Tools ... MUST:" in 7.5.1) are split into one row per bullet. Occurrences were counted by an exact, case-sensitive search of the spec text, so a row check can be repeated.

## T01.1.2 Ambiguities in the spec

Each entry gives the spec text, the behavior AmberIndex adopts, Terrazzo's behavior beside it, and the DTCG test suite's position where it has one. Every entry is **DECIDED**: A01, A02, A04 and A28 by the earlier decisions they cite, and A03 to A30 by the owner adopting every recommended behavior as a set. [../../../project_decisions.md](../../../project_decisions.md) (Spec ambiguity rulings) points here as the record and repeats the rulings consumers notice most. Terrazzo paths are relative to the repository root at the commit pinned at the top.

### A01 Comments and trailing commas in the spec's own examples

- **Spec:** section 4: "Design token files are JSON (https://www.json.org/) files". Examples 10, 11, 14 to 18, 22, 23, 34 and 35 contain `//` comments, `/* */` comments or trailing commas, which JSON forbids. Examples are non-normative (section 1).
- **AmberIndex:** DECIDED (D-03): accepted and kept byte for byte by default; rejected under `Strict`.
- **Terrazzo:** comments accepted, trailing commas rejected. `packages/parser/src/lib/momoa.ts` lines 4 to 10 parse with `mode: 'jsonc'` and do not set `allowTrailingCommas`, whose default is `false` (momoa `js/src/parse.js` line 50, momoa commit `c9792ae`). Test: `packages/parser/test/parse.test.ts` "JSONC" (line 952). So a file with a trailing comma that AmberIndex accepts fails in Terrazzo; the Phase 15 docs should say so.
- **DTCG suite:** no fixture uses comments or trailing commas.

### A02 Examples that break the normative text

- **Spec:** Example 12 uses `"$type": "string"`, which is not a section 8 type. Examples 15 to 18 use values such as `"#blue"`, `"16px"` and `"1px solid"` with no `$type` anywhere, which 5.2.2 makes invalid. Example 14 overrides a `dimension` with the string `"100px"` instead of the 8.2 object. Example 37's `typography` values have no `letterSpacing`, which 9.8 requires ("The value MUST be an object with the following properties"). Example 54 does not parse even as JSONC (no comma before `"inner-shadow"`, and the outer object is never closed).
- **AmberIndex:** DECIDED by existing rules, no new decision: examples are non-normative (section 1), so they are judged by the normative text. `string` is a non-standard type kept raw (official types only; Phase 18); untyped values are missing-type errors (never guessed); Example 37's typography values fail with a missing member (Phase 10); Example 54 is malformed JSON. Fixtures copied from spec examples must carry their expected errors rather than be assumed valid.
- **Terrazzo:** `string`, `boolean` and `link` are Terrazzo types, validated by default (`packages/parser/src/lint/plugin-core/index.ts` lines 103 to 105).
- **Tests:** `Spec_6_3_Example12StringTypeKeptRaw`, `Spec_6_4_3_Example15UntypedValuesAreReported`.

### A03 Duplicate member names

- **Spec:** silent. RFC 8259 section 4: object names "SHOULD be unique", and with duplicates the behavior of receiving software "is unpredictable".
- **AmberIndex:** DECIDED (D-07): keep both members byte for byte; the last occurrence is the effective one; report a warning-level `TokenError` at the later occurrence naming both positions; error under `Strict`. An edit addressed to a path that has duplicate members is refused (document unchanged) rather than guessing which text to change.
- **Terrazzo (code reading):** no duplicate check. momoa keeps both members; `getObjMember` returns the first (`packages/json-schema-tools/src/momoa.ts` lines 45 to 53) but `momoa.evaluate` builds values with later members overwriting earlier ones (momoa `js/src/evaluate.js` lines 61 to 72), and the token walk registers both under one ID, so in practice the last wins silently.
- **DTCG suite:** no fixture.
- **Tests:** `Spec_4_DuplicateMemberLastWinsWithWarning`, `Spec_4_DuplicateMemberRejectedUnderStrict`, `Spec_4_DuplicateMemberRoundTrips`, `Spec_4_EditOnDuplicatedPathIsRefused`.

### A04 JSON Pointer: MAY or MUST

- **Spec:** 6.6: "tools MAY also support JSON Pointer notation"; 6.6.2: "Tools MUST support JSON Pointer references"; 7.1.2 and 7.5.1 also say MUST.
- **AmberIndex:** DECIDED by the design doc's coverage table ("`$ref` JSON Pointer: Yes"): treated as MUST.
- **Terrazzo:** supported (`packages/parser/src/parse/process.ts` lines 50 to 111).
- **DTCG suite:** positive `references/json-pointer-basic.json` and `json-pointer-subproperty.json`.

### A05 Type determination order (5.2.2 against 6.7.3)

- **Spec:** 5.2.2 (MUST, ordered): if the value is a reference, the referenced token's resolved type; otherwise the closest parent group's `$type`; otherwise invalid. 6.7.3 (precedence list): explicit `$type`, "Resolved group's $type property (after extension resolution)", parent group's `$type`, invalid; it has no alias step. Section 8: a token may "inherit a type from one of its parent groups, or be an alias of a token that has the desired type" (no order).
- **AmberIndex:** DECIDED: explicit `$type`; else, if the value is a whole-value reference (`{a.b}` or a `$ref` per A07), the target's resolved type; else the nearest group's `$type`, with groups taken after `$extends` resolution (the 6.7.3 detail); else a missing-type error. Reason: 5.2.2 is the only ordered MUST that covers aliases, and 6.7.3 omits aliases rather than contradicting it. Consequence: an untyped alias inside a group whose `$type` differs from the target's takes the target's type, with no error.
- **Terrazzo (code reading):** explicit, then group, then alias target: `$type: originalToken.$type || group.$type` (`packages/parser/src/parse/token.ts` line 77); the target's type is used only when that is empty (lines 633 to 635); when the group type differs from the target's, Terrazzo reports "Cannot alias to $type ..." (lines 567 to 573). Its test `packages/parser/test/parse.test.ts` "aliases get updated" (line 136) covers only the case with no group type. AmberIndex and Terrazzo therefore differ exactly when an untyped alias sits in a typed group whose type differs from the target's: AmberIndex resolves it, Terrazzo reports an error.
- **DTCG suite:** `group/type-inheritance.json` does not cover the conflict.
- **Tests:** `Spec_5_2_2_AliasTypeWinsOverGroupType`, `Spec_6_7_3_ExtendedGroupTypeApplies`.

### A06 `$ref` syntax and scope

- **Spec:** 6.6.2 and 7.1.2 cite RFC 6901; 7.4.1: "Root reference: #/"; every example is a same-document `#/...` pointer; 7.4.6 shows `#/brand colors/primary` with a raw space. Nothing describes other files or URLs. RFC 6901 section 6 says a pointer used as a URI fragment percent-encodes characters not allowed there.
- **AmberIndex:** DECIDED: (1) same document only: a `$ref` string that does not start with `#` (`other.tokens.json#/a`, `https://...`) is an unsupported-reference error at that token, the text is kept raw, and AmberIndex never opens a file or the network for it (inputs are streams with no base location, web and Unity players have no file system, and untrusted files must not trigger fetches); (2) the `#/` prefix is required, and `#` alone (the whole document) is an error; (3) RFC 6901 evaluation: `~0` and `~1` are the only escapes (`~` followed by anything else is a syntax error); empty segments and a trailing `/` are legal syntax naming the member `""`, so they normally end as missing-target errors; (4) no percent-decoding, so `#/brand colors/primary` works as 7.4.6 shows and names containing `%` (`opacity.50%`) are not misread.
- **Terrazzo:** resolves other files and URLs: `packages/json-schema-tools/src/bundle.ts` lines 157 to 200 load relative files and `https:` URLs through a `req` callback and hoist them under `$defs`; `#` and `#/` are rejected ("can't recursively embed its parent document", lines 163 to 170; test `packages/parser/test/json-refs.test.ts` "root $refs throw error", line 277). `packages/json-schema-tools/src/parse-ref.ts` lines 24 to 72 treat a leading `/` without `#` as same-document, drop empty segments, and do no percent-decoding.
- **DTCG suite:** negative `references/json-pointer-missing-hash.json`, `json-pointer-empty-path.json`, `json-pointer-double-slash.json`, `json-pointer-trailing-slash.json`, `json-pointer-space-in-path.json` ("unencoded space"). Each also targets a path that does not exist, so each fails under this ruling too; the suite's claim that spaces must be encoded contradicts 7.4.6 and is not adopted.
- **Tests:** `Spec_6_6_2_ExternalRefIsReportedAndKeptRaw`, `Spec_7_4_1_WholeDocumentPointerIsReported`, `Spec_7_4_1_PointerWithSpaceResolves`, `Spec_7_4_1_InvalidTildeEscapeIsReported`, `Spec_7_4_1_PointerIsNotPercentDecoded`.

### A07 `$ref` placement and what a pointer may target

- **Spec:** Example 21 makes `$ref` the whole token object (`"alias": { "$ref": "#/base" }`, a pointer to a token). Example 32 puts `$ref` beside `$type` with no `$value` and says `"$ref": "#/colors/blue/$value"` "is equivalent to" `"{colors.blue}"`. Examples 35 to 37 put `{ "$ref": ... }` objects inside a `$value`. But 6.1 says an object without `$value` is a group, which would make Examples 21 and 32 groups. The 7.1.2 table says pointers target "Any document location"; 7.4.2 lists `#/colors/blue/$type` as an access pattern; 7.4.6 equates `#/colors/blue` with `{colors.blue}`.
- **AmberIndex:** DECIDED, following the spec text and the DTCG suite: (1) an object outside `$value` and `$extensions` that has `$ref` and no `$value` is a token whose value is the pointer target (Examples 21 and 32); its own `$type`, `$description` and other members apply as usual; (2) a `{ "$ref": "..." }` object inside a `$value` stands for the target value at that position (Examples 35 to 37), but only when `$ref` is its one member and its value is a string, the form every spec example and suite fixture uses; with sibling members, or a non-string `$ref`, the object is ordinary content parsed as the position's value (so it typically fails with a missing member or the wrong JSON kind), its `$ref` an unknown `$` member, never substituted or merged; (3) a pointer may target a token's `$value`, a location inside it, or a whole token object (read as that token's value, per 7.4.6 and Example 21); a pointer to a group, to `$type`, `$description` or other metadata, or to non-token data is an error; (4) `$ref` together with `$value` in one object is an error; (5) a `$ref` inside `$extensions` is never interpreted. A whole-value `$ref` counts as a reference for type determination (A05) and for rename rewriting (Phase 03 rewrites the pointer text).
- **Terrazzo:** JSON Schema style substitution: an object holding `$ref` is replaced by the target merged with its sibling members (`packages/parser/src/parse/process.ts` lines 79 to 111), which AmberIndex rejects inside a `$value`: a sibling would make the substituted value depend on a merge rule the spec never states. Group `$ref`s work (test "group $refs", `json-refs.test.ts` line 89) and so do metadata `$ref`s (`$type: { "$ref": "#/b/$type" }`, test "string $refs (literal)", line 122). By the same code, Example 32's form becomes the target value object merged with `$type`, with no `$value`, so it would not be a token (code reading, not executed).
- **DTCG suite:** positive `references/json-pointer-basic.json` and `json-pointer-subproperty.json` use Example 32's form; negative `json-pointer-to-group.json`, `json-pointer-to-metadata.json`, `json-pointer-to-description.json` and `ref-and-value-both-present.json`. The ruling matches the suite and differs from Terrazzo.
- **Tests:** `Spec_7_1_2_RefInPlaceOfValueResolves`, `Spec_7_3_RefInsideValueResolves`, `Spec_7_4_2_PointerToTypeIsReported`, `Spec_7_4_2_PointerToGroupIsReported`, `Spec_7_1_2_RefAndValueTogetherIsReported`; Phase 10: `ReferencePrecedenceTests.Ref_with_siblings_or_a_non_string_ref_is_not_a_reference_in_a_single_value` and `..._in_a_composite`.

### A08 Names that differ only by case

- **Spec:** 5.1: valid (Example 2); "Tools MAY display a warning when token names differ only by case".
- **AmberIndex:** DECIDED: both tokens load; a warning-level `TokenError` names both paths, in default and `Strict` mode alike. D-06 therefore never makes a case-only collision a `Strict` error, since that would reject a file the spec calls valid.
- **Terrazzo (code reading):** no such check in `packages/parser/src`; both tokens load silently.
- **Tests:** rows 5.1-3 and 5.1-5.

### A09 Unknown `$` members, and `$schema` at the root

- **Spec:** 5.1.1: names "MUST NOT begin with the $ character" because `$` is kept for "any new properties introduced by future versions of this spec"; 6.8: "MUST validate that token names do not conflict with reserved properties". Nothing says what to do with an unknown `$` property.
- **AmberIndex:** DECIDED: a `$` member that is not a property defined for its position (`$value`, `$type`, `$description`, `$deprecated`, `$extensions`; `$extends` and `$root` in groups; `$ref` per A07) is an unknown property: kept raw, round-trips, never treated as a token or group (so nothing under `$defs` or `$themes` is listed), and reported as a warning; error under `Strict`. Exception: `$schema` at the document root is accepted silently in both modes, because every DTCG test-suite fixture and Terrazzo's real-world fixtures begin with `"$schema": "https://www.designtokens.org/schemas/2025.10/format.json"`, and `Strict` would otherwise reject the official positive fixtures. T02.2.1 currently calls a `$` name an invalid-name error and should cite this decision instead.
- **Terrazzo (code reading):** no name validation in `packages/parser/src`; a root `$defs` serves as a store for `$ref` targets (test "local $refs + $defs + $type inheritance", `json-refs.test.ts` line 143).
- **DTCG suite:** negative `metadata/unsupported-dollar-property.json` (`$customProp` on a token), consistent with the `Strict` behavior.
- **Tests:** `Spec_5_1_1_DollarPrefixedNameIsReported`, `Spec_5_1_1_UnknownDollarMemberRoundTrips`, `Spec_5_1_1_RootSchemaMemberAcceptedUnderStrict`, `Spec_5_1_1_DollarDefsContentIsNotListed`.

### A10 `$extends` reference syntax

- **Spec:** the 6.4 example uses `"$extends": "{button}"`, curly braces naming a group, although 7.1.1 says curly braces "can ONLY target complete tokens"; 6.4.5: "$extends supports the same reference formats as design token aliases"; 6.4.8: equivalent to `"$ref": "#/group"`.
- **AmberIndex:** DECIDED: accept `{group.path}` (a group target, an explicit exception to 7.1.1) and also a same-document pointer string `"#/group/path"` (6.4.5 "same reference formats"; syntax as A06). A target that is a token, missing, or anything else is an error (6.4, 6.4.6).
- **Terrazzo:** curly form only; `"$extends": "bad-value"` gives "$extends must be a valid alias" (`packages/parser/src/parse/process.ts` lines 136 to 143; test `packages/parser/test/extends.test.ts` "invalid: non-alias"), so a `#/` string is rejected. A file using `#/` would load in AmberIndex but not in Terrazzo.
- **DTCG suite:** only the curly form.
- **Tests:** `Spec_6_4_5_ExtendsWithPointerStringResolves`, `Spec_6_4_ExtendsToTokenIsReported`.

### A11 `$extends` merge granularity

- **Spec:** 6.4.2 and 6.4.3 describe a deep merge with "Complete replacement: When overriding, the entire token definition is replaced (not merged property-by-property)". 6.4.1 and 6.4.7 say the semantics are "equivalent to JSON Schema $ref" (in JSON Schema 2020-12 a `$ref` with siblings does not merge at all; both apply as constraints). 6.4.8: "the user-visible behavior MUST match the deep merge semantics described in this specification".
- **AmberIndex:** DECIDED: implement the merge 6.4.2 and 6.4.3 describe, since 6.4.8 makes the user-visible behavior win: groups merge recursively by path; a token defined locally replaces the inherited token whole (none of its inherited `$type`, `$description`, `$extensions` or `$value` members survive); group properties (`$type`, `$description`, `$deprecated`, `$extensions`) are inherited unless the extending group sets them, in which case the local one replaces the inherited one entirely (no merging inside `$extensions`).
- **Terrazzo (code reading):** deep-merges everything, tokens included: `mergeObjects` recurses into every object member (`packages/json-schema-tools/src/momoa.ts` lines 96 to 136), so a local token keeps inherited members it does not set (an inherited `$type`, or a `hex` inside an inherited color `$value`). That contradicts 6.4.3's "Complete replacement".
- **DTCG suite:** `group/extends-nested-override.json` (positive) does not tell the two apart.
- **Tests:** `Spec_6_4_3_LocalTokenReplacesInheritedTokenWhole` (fixture: an inherited token with `$type` and `$description`, overridden locally with only `$value`; expected: the override has no description and gets its type only from its groups or alias).

### A12 Type context of inherited tokens

- **Spec:** 6.7.3: "Resolved group's $type property (after extension resolution)"; Example 22: `extended` sets `$type: "dimension"` and inherits `base.primary` (a color with no `$type` of its own), and "must satisfy both its local $type: "dimension" constraint and any applicable constraints from the referenced base group".
- **AmberIndex:** DECIDED: an inherited token is typed where it lands: its own `$type`, else its alias target, else the nearest group of the extending group after resolution (so an inherited group-level `$type` applies unless the extending group sets one). In Example 22, `extended.primary` becomes a `dimension` holding a color value, a type mismatch reported once Phase 10 validates dimensions (raw in v1). Authors who extend groups should put `$type` on the tokens themselves.
- **Terrazzo (code reading):** the same placement: the merged node carries the local `$type` (local wins in `mergeObjects`), and group types are computed on the merged tree (`groupFromNode`, `packages/parser/src/parse/token.ts` lines 212 to 250).
- **Tests:** `Spec_6_7_3_InheritedTokenTakesExtendingGroupType`.

### A13 Aliases to paths that exist only through `$extends` (T02.6.3)

- **Spec:** silent; 6.4.2: the merge "creates a new resolved group that combines inherited and local content".
- **AmberIndex:** DECIDED: inherited paths are real paths of the resolved document, so `{extended.spacing}` resolves to the inherited token; an alias inside an inherited token keeps its absolute target (`{button.color}` copied into `button-primary` still points at `button.color`). Editing an inherited token edits its defining text in the base group (T02.6.2), and the edit result reports every path whose resolved value changed (Phase 03 Decisions).
- **Terrazzo:** `$extends` is flattened into the document before aliases resolve (`packages/parser/src/parse/process.ts` step 2, lines 113 to 208, then step 3c, lines 268 to 277), so inherited paths resolve and aliases stay absolute (tests `extends.test.ts` "override + extension" and "deep extension").
- **Tests:** `Spec_6_4_2_AliasToInheritedPathResolves`, `Spec_6_4_2_InheritedAliasKeepsAbsoluteTarget`.

### A14 What counts as an `$extends` cycle

- **Spec:** 6.4.4: Example 16 (`button.secondary` extends `{button}`, its own ancestor) and Example 17 (two groups extending each other) are invalid; Example 18 (siblings extending the same group) is valid. Extending a descendant is not mentioned.
- **AmberIndex:** DECIDED: build a dependency graph where a group depends on the group it extends and on every group it contains, and report a cycle in that graph on every group in it. That makes Example 16 (`button` contains `secondary`, which extends `button`) and Example 17 cycles, keeps siblings legal (Example 18), and allows extending a descendant, which resolves in finite steps. Terrazzo rejects the descendant case; AmberIndex allows it.
- **Terrazzo (code reading):** `packages/parser/src/parse/process.ts` lines 145 to 156 flag a target that is an ancestor or a descendant (a prefix test in both directions). One `extendsChain` array is shared by the whole document walk (line 202), which on reading would also flag the second sibling in Example 18; Terrazzo's tests cover self-reference and mutual cycles but not siblings, so this is unconfirmed.
- **DTCG suite:** negative `group/circular-extends.json`; positive `group/multi-level-extends.json`.
- **Tests:** `Spec_6_4_4_ExtendingAncestorIsCircular`, `Spec_6_4_4_SiblingsMayExtendSameGroup`, `Spec_6_4_4_ExtendingDescendantIsAllowed`, `Spec_6_4_4_MultiLevelExtendsResolves`.

### A15 A curly reference to a group that has `$root`

- **Spec:** the Example 10 comments: `{color.accent.$root}` resolves to the root token and "{color.accent} is an invalid token reference (refers to a group, not a token)"; 6.7.2: the path includes `$root`. The comment sits in a non-normative example, but 7.1.1 ("can ONLY target complete tokens") is normative.
- **AmberIndex:** DECIDED: follow the spec: the path is `color.accent.$root`, and `{color.accent}` is an alias-to-group error whose message suggests `{color.accent.$root}`.
- **Terrazzo:** token IDs drop `.$root` (`packages/parser/src/parse/token.ts` line 64), and `{color.accent}` falls back to the `$root` token (lines 502 to 506). Files written for Terrazzo that use `{color.accent}` will report errors in AmberIndex, and listings differ (`color.accent` in Terrazzo, `color.accent.$root` in AmberIndex).
- **Tests:** `Spec_6_2_AliasToGroupWithRootIsReported`, `Spec_6_7_2_RootTokenPathIncludesRootSegment`.

### A16 Alias string syntax

- **Spec:** 7.1.1 and 7.4.4: "Extract token path from {group.token}", "Split path"; 7.4.6 allows spaces inside names (`{brand colors.primary}`). Nothing covers partial strings (`"{a.b}px"`), spaces around segments, empty segments, or empty names (an empty JSON string is a valid name under 5.1).
- **AmberIndex:** DECIDED: a string is an alias only when the whole string is `{`, a path, `}`; the path splits on `.` with no trimming (so `{ colors . color }` names ` colors ` and ` color `); an empty segment (`{a..b}`, `{}`) is an invalid-reference error; a whole-brace string containing another `{` or `}` is an invalid-reference error; braces elsewhere in a string (`"Use {a.b}"`) are plain text. A member named `""` is legal but cannot be reached by an alias, so it gets a warning.
- **Terrazzo:** alias pattern `^\{([^}]+)\}$` (`packages/token-tools/src/id.ts` line 4), no trimming; any other string containing `{` or `}` in a token of a DTCG type is an "Invalid alias syntax." error (`packages/parser/src/parse/token.ts` lines 555 to 561), stricter than this ruling for plain strings.
- **DTCG suite:** negative `references/reference-with-spaces.json` (`"{ colors . color }"`; fails as a missing target under this ruling), `reference-syntax-missing-brace.json`, `reference-empty.json`.
- **Tests:** `Spec_7_1_1_PartialBraceStringIsNotAnAlias`, `Spec_7_1_1_EmptySegmentIsReported`, `Spec_7_1_1_SpacesAreNotTrimmed`, `Spec_5_1_EmptyNameRaisesWarning`.

### A17 Curly references into non-token data

- **Spec:** 7.1.1 (normative): "Curly brace references can ONLY target complete tokens"; 7.4.4: "Validate token: Ensure target has $value property". Yet the Example 38 table in 7.5.2 resolves `{ambiguous.metadata.0}` to `"Info about first item"`, a plain member that is not a token.
- **AmberIndex:** DECIDED: follow 7.1.1 and 7.4.4: that reference is an error. The members in Example 38 are themselves invalid (plain non-token members of a group, reported under D-03).
- **Terrazzo:** "Could not resolve alias" when the target is not a token (`packages/parser/src/parse/token.ts` lines 507 to 509).
- **Tests:** `Spec_7_5_2_AliasToNonTokenMemberIsReported`.

### A18 Curly references inside non-composite values; which positions count as references

- **Spec:** section 9: composite sub-values may be references; 7.3: "Property-level references require JSON Pointer syntax ($ref) and cannot be expressed using curly brace syntax". Nothing explicit about, for example, a `dimension`'s `value` or a `color`'s `components`.
- **AmberIndex:** DECIDED: a curly-brace reference is recognized only as a whole `$value`, as a composite sub-value, or as an element of a composite array, and only where a token type can fill the position. Inside a non-composite value (`{ "value": "{n}", "unit": "px" }`) the string is an invalid value (a Phase 10 error), not a reference, and a rename does not rewrite it. Exception inside composites: `strokeStyle`'s `lineCap`, `shadow`'s `inset` and a whole `dashArray` take no DTCG type (a keyword, a JSON boolean, an array of dimensions), so a curly string there is also an invalid value (`ReferenceNotAllowed`), not a reference. `{ "$ref": ... }` objects (one string `$ref` member, A07) may appear at any position inside a `$value` (7.3), those three included.
- **Terrazzo:** descends only into the composite properties it knows (`EXPECTED_NESTED_ALIAS`, `packages/parser/src/parse/token.ts` lines 428 to 465 and 540 to 551), the same positions; elsewhere the string stays literal and the type's lint rule rejects it.
- **DTCG suite:** negative `references/dimension-curly-brace-in-subvalue.json`, `color-curly-brace-in-subvalue.json`, `duration-curly-brace-in-subvalue.json`, `cubicBezier-curly-brace-in-subvalue.json`.
- **Tests:** `Spec_9_CompositeSubValueAliasRewrittenOnRename`, `Spec_7_3_CurlyBraceInsideDimensionIsNotAReference`; Phase 10: `StrokeStyleValueTests` and `ShadowValueTests` (`ReferenceNotAllowed` at `lineCap`, `dashArray`, `inset`), `CompositeReferenceTests.Ref_object_where_no_token_type_fits_has_no_type`.

### A19 Array references inside composite values

- **Spec:** 9.1: "References in arrays always resolve to a single value of the appropriate type, never to arrays themselves" and "No flattening: When referencing an array, the entire referenced array is treated as a single element"; 9.6 and 9.7: references "resolve to single ... objects and do not cause array flattening". Yet Example 57 references `gradient.start-stop`, a gradient token whose value is a one-element array, as one stop, and 9.7 only allows gradient values that are arrays.
- **AmberIndex:** DECIDED by recommendation (Phase 10, F10.4): an alias element of a `shadow` or `gradient` array must name a token of the same type, and stands for one shadow object or gradient stop. A target whose value is one object stands for it; a target whose value is an array of exactly one item stands for that item, so the spec's own Example 57 is valid; a target whose value is an array of any other length is a type mismatch at the referencing token, never flattened into the array (9.1). A `$ref` element must point at one shadow object or stop. Rejected: reading each reference element as the target's whole value nested as one element, which makes Example 57 invalid. The parsers list such elements with the composite's own type (`ValueReference.Type`); the resolver applies the rule. The contradiction is listed in `upstream_outstanding_issues.md` for the DTCG community group.
- **Terrazzo:** not examined.
- **DTCG suite:** positive `references/gradient-array-refs.json` and negative `gradient-ref-to-non-gradient-stop.json` do not settle it.

### A20 The document root as a group

- **Spec:** silent about the root object; the 6.1 definition (an object without `$value` is a group) covers it.
- **AmberIndex:** DECIDED: the root object is a group with the empty path and may hold group properties (`$type` inherited by everything, `$description`, `$deprecated`, `$extensions`); a root object with `$value` (a token with no name) is an error; a root that is not an object is malformed (T02.1.1).
- **Terrazzo:** accepts a root `$type` (test `packages/parser/test/parse.test.ts` "inheritance works", line 163).
- **DTCG suite:** every fixture has `$description` (and `$schema`, A09) at the root.
- **Tests:** `Spec_6_1_RootTypeInheritsToAllTokens`, `Spec_6_1_RootWithValueIsReported`.

### A21 Wrong JSON types for properties, and what stays usable after an error

- **Spec:** 5.2.1: `$description` MUST be a string; 5.2.2: `$type` MUST be a string; the 5.2.4 and 6.3.1 tables list `true`, `false` or a string for `$deprecated`; 5.2.3: `$extensions` "is an object". The spec does not say whether such an error invalidates the token. 6.1 calls value plus children "an invalid structure".
- **AmberIndex:** DECIDED general rule: (a) a wrong JSON type in a metadata property (`$description`, `$deprecated`, `$extensions`) is an error at the token or group path, the property is exposed raw, and the token's value still resolves; (b) a structural or typing error (value plus children, invalid name, missing or non-string `$type`, bad reference, cycle, type mismatch) leaves that token without a resolved value, and after a reload its handles keep their last good value; (c) no error stops other tokens from resolving (T02.9.1). For value plus children, the object is a token (6.1: "The presence of a $value property definitively identifies an object as a token") with no resolved value, and its child objects are not listed.
- **Terrazzo (code reading):** no JSON-type checks on these properties in `packages/parser/src`; for value plus children, both the token and its children are registered (`packages/parser/src/parse/process.ts` lines 220 to 237 visit every object) and no error is raised.
- **DTCG suite:** negative `metadata/description-not-string.json`, `deprecated-number.json`, `deprecated-object.json`, `extensions-not-object.json`, `type-not-string.json`, `group/both-value-and-children.json`.
- **Tests:** rows 5.2.1-6, 5.2.4-1 and 6.1-3, plus `Spec_5_2_3_NonObjectExtensionsIsReported`, `Spec_5_2_1_TokenWithBadDescriptionStillResolves`.

### A22 `$value: null`, and shape checks for raw types in v1 (T02.7.3)

- **Spec:** `null` is a JSON value, but no type in section 8 or 9 allows it.
- **AmberIndex:** DECIDED: in v1 a `null` `$value` is reported for every type (one cheap check that needs no Phase 10 type model), and a `number` token whose value is not a JSON number is a type mismatch; every other shape check waits for Phase 10. T02.7.3 records this. Refinement: Phase 02 also checks the JSON kind and the enumerated keyword values (such as the `fontWeight` keywords) of official types, a Violation that is an error under `Strict` ([../../../project_decisions.md](../../../project_decisions.md), Diagnostics and `Strict`); full value validation stays in Phase 10.
- **Terrazzo:** left to the per-type lint rules (`packages/parser/src/lint/plugin-core/rules/valid-*.ts`), not the parser.
- **DTCG suite:** negative `metadata/value-null.json`.
- **Tests:** `Spec_8_NullValueIsReported`.

### A23 Telling an incomplete token from an empty group (6.5)

- **Spec:** 6.5: tools "SHOULD provide clear error messages when an object appears to be an incomplete token rather than an intentional empty group".
- **AmberIndex:** DECIDED: a warning when an object holds no tokens or groups but has a `$type` (a token missing `$value`), or has plain members named `value` or `type` (the legacy Style Dictionary shape, which also gets the D-03 note-member warning). Nothing else is guessed; an empty group with only `$description` or `$deprecated` (Example 19) gets no warning.
- **Terrazzo (code reading):** no such message found.
- **Tests:** `Spec_6_5_IncompleteTokenRaisesWarning`, `Spec_6_5_EmptyGroupWithDescriptionRaisesNoWarning`.

### A24 What the 6.7.1 "resolution order" means

- **Spec:** "When processing groups, tools MUST follow this resolution order: Local tokens ... Root tokens ... Extended tokens ... (if not overridden) ... Nested groups - Process recursively". It does not say whether this is precedence, evaluation order or output order.
- **AmberIndex:** DECIDED: read it as precedence (a local definition, `$root` included, beats an inherited one at the same path) and as the order of the token listing within an extending group: the group's own members in document order, then the inherited tokens that were not overridden, in their source order. Elsewhere the listing stays in document order (T02.8.4).
- **Terrazzo:** sorts token IDs alphabetically by default (`packages/parser/src/parse/process.ts` lines 298 to 314), so no order is observable.
- **Tests:** `Spec_6_7_1_LocalTokenWinsOverInherited`, `Spec_6_7_1_InheritedTokensListedAfterLocalMembers`.

### A25 "The same error detection and reporting patterns used by JSON Schema validators" (6.4.6)

- **Spec:** 6.4.6 lists unresolvable references, invalid targets, circular references and "Constraint violations: When local properties violate inherited constraints", and requires JSON Schema validator patterns; 6.7.3 says type inheritance with `$extends` "is determined by constraint validation rather than explicit merge rules".
- **AmberIndex:** DECIDED: report the three concrete conditions (missing target, non-group target, cycle) as their own error kinds, and treat "constraint violations" as the ordinary type checks run on the merged tokens (a merged token whose value does not fit its type is a type mismatch). No JSON Schema validator is used or imitated (no dependencies; 6.4.7 allows a native implementation).
- **Terrazzo:** the same three conditions ("Could not resolve $extends", "$extends must resolve to a group of tokens", "Circular $extends detected", `packages/parser/src/parse/process.ts` lines 145 to 170) and no constraint concept.
- **Tests:** rows 6.4-2, 6.4.4-1 and 6.4.6-1.

### A26 Which tokens a cycle error names; one graph or several

- **Spec:** 7.2.3: an error "affecting all tokens in the circular chain"; 6.7.4 covers aliases, `$extends` and `$ref`. Silent on tokens that reference into a cycle without being in it, and on cycles that mix `{}` and `$ref`.
- **AmberIndex:** DECIDED: two graphs: (1) the group graph of `$extends` and containment (A14), resolved first; (2) one value-reference graph holding both `{}` and `$ref` edges over the merged tree (T02.5.3). Every token in a cycle gets a circular-reference error naming the whole cycle; a token that only leads into a cycle gets a different kind (unresolvable because its target is in a cycle) naming the first token of the cycle, so the `Errors` list never calls it circular.
- **Terrazzo:** separate checks for `$ref` cycles (`packages/parser/src/parse/process.ts` lines 63 to 72) and alias cycles (`packages/parser/src/parse/token.ts` lines 497 to 499); by default the first error ends the parse with an exception (test "circular $refs throw error", `json-refs.test.ts` line 292).
- **DTCG suite:** negative `references/circular-reference-chain.json`, `self-reference.json`, `json-pointer-circular-with-ref.json`, `group/circular-extends.json`.
- **Tests:** `Spec_7_2_3_CycleReportsEveryTokenInChain`, `Spec_7_2_3_TokenLeadingIntoCycleGetsUnresolvableError`, `Spec_6_7_4_MixedAliasAndRefCycleIsReported`.

### A27 "Deprecated patterns" (6.8)

- **Spec:** 6.8: tools "SHOULD provide warnings for deprecated patterns", with no list of patterns.
- **AmberIndex:** DECIDED: no warning in v1. In Phase 10, warn when a value uses a pre-2025.10 string form (`"#ff0000"` colors, `"16px"` dimensions, `"200ms"` durations), the one pattern the 2025.10 format clearly retired. A `"#rrggbb"` or `"#rrggbbaa"` color, which AmberIndex writes by choice (`TokenColorForm.Hex`), is reported only under `Strict` (project_decisions, Scope and format).
- **Terrazzo:** warns that "string colors will be deprecated in a future version" (`packages/parser/src/parse/normalize.ts` line 188).
- **Tests:** `Spec_6_8_LegacyStringColorRaisesWarning` (Phase 10).

### A28 "Throw an error" (6.7.4)

- **Spec:** 6.7.4: "Tools MUST detect and throw an error on circular references".
- **AmberIndex:** DECIDED: "throw" is read as "report". Load and reload never throw (design doc, Requirements; [../../../project_decisions.md](../../../project_decisions.md), Architecture: "Never throw during a reload"); the cycle is a `TokenError`.
- **Terrazzo:** throws by default (test "circular $refs throw error", `packages/parser/test/json-refs.test.ts` line 292).

### A29 Unknown and non-standard types in default mode

- **Spec:** section 8: "every design token MUST use one of these types"; 5.2.2: the `$type` value is "one of the values specified in this specification's respective type definitions".
- **AmberIndex:** DECIDED that such tokens are read, kept raw, listed, readable through the raw lookup and written back unchanged (project_decisions, Scope and format), and that `Strict` rejects them (D-06). DECIDED: in default mode also report a warning-level `TokenError` per token, consistent with D-03's note-member warning, so the `Errors` list shows the file is not portable DTCG. Consumers filter by kind if they expect Terrazzo's `boolean` and `string`.
- **Terrazzo:** `boolean`, `string` and `link` are first-class (lint rules `valid-boolean`, `valid-string`, `valid-link` on by default, `packages/parser/src/lint/plugin-core/index.ts` lines 103 to 105); other unknown types parse without error (code reading).
- **DTCG suite:** negative `metadata/type-unknown.json` (`"customType"`): the suite expects an error, which AmberIndex gives under `Strict`, and a warning by default under this ruling.
- **Tests:** `Spec_8_NonStandardTypeKeptRawWithWarning`, `Spec_8_NonStandardTypeRejectedUnderStrict`.

### A30 Number range and precision

- **Spec:** 8.7: "The value MUST be a JSON number value". JSON allows any magnitude and precision; the spec says nothing about range.
- **AmberIndex:** DECIDED: the source text is always kept (round trip); the resolved value is the nearest `double`; a number that overflows `double` (for example `1e400`) is a conversion error at the token path, not infinity; `-0` resolves to negative zero; digits beyond `double` precision are rounded in the resolved value only. `GetInt32` and `GetSingle` rules stay with T01.3.2.
- **Terrazzo:** JavaScript numbers (IEEE double), so `1e400` becomes `Infinity` with no error (language behavior; not executed).
- **Tests:** `Spec_8_7_NumberOverflowIsReported`, `Spec_8_7_NegativeZeroResolves`, `Spec_8_7_NumberFormattingRoundTrips`.

### A31 Override layers (pointer only)

The Format Module says nothing about combining files. Layering follows the Resolver Module (D-05), and the points the Resolver Module leaves open are decided in [../../../project_decisions.md](../../../project_decisions.md) (Scope and format): a later layer's token replaces the earlier token whole, so it may change `$type`; group-level properties set in several layers take the later layer's value per property; `$extends` applies after the merge. Terrazzo differs: it merges multiple inputs with `mergeDocuments` (`packages/json-schema-tools/src/momoa.ts` line 72 onward), which deep-merges, so in Terrazzo a later file overrides a token member by member.

## T01.1.3 Existing DTCG conformance test sets

Answer to the design doc's open question "Whether a DTCG conformance test set exists to run against": **yes**. Since September 2026 the DTCG community group publishes an official fixture set for the 2025.10 Format and Resolver Modules. Licences below were read from each repository's licence file at the pinned commit.

| Set | What exists | Location (pinned) | Licence | Vendor as conformance fixtures? | Feeds the byte-identical round-trip corpus? |
|---|---|---|---|---|---|
| DTCG test suite (`@dtcg/test-suite`) | 253 JSON files: 220 Format Module fixtures (93 positive, 127 negative) in folders by feature (`references`, `group`, `metadata`, `token-name`, `numbers`, one folder per type), 30 Resolver Module fixtures (10 positive, 20 negative), and 3 `manifest.json` files giving each test's id, type (`PositiveEvaluationTest` or `NegativeEvaluationTest`), name, purpose, input file and features. Added by community-group PR #413 (commit `8e43819`, 2026-09-08). Valid-or-invalid only: no fixture states expected resolved values or error kinds. | [community-group `test-suite/` at `882ebd6`](https://github.com/design-tokens/community-group/tree/882ebd6716abef9a46d8ef5fb12e82009d6cee2e/test-suite) | Repository `LICENSE.md`: reports under the W3C Software and Document License; "Contributions to Test Suites and Other Software are made under the W3C 3-clause BSD License". GitHub shows NOASSERTION (no SPDX licence file). Both are permissive and require keeping the copyright and licence notice. | **Yes.** Vendor the Format fixtures and manifests with the `LICENSE.md` text and a notice naming the source commit (T02.10.2). Resolver fixtures wait for Phase 17. | **Yes.** All 253 files are valid JSON (checked); each should round-trip byte-identically, the negative ones too, since a DTCG error never blocks saving. They are uniformly prettier-formatted (LF, two-space indent), so they add breadth of structure, not formatting variety. |
| DTCG JSON Schemas (`@dtcg/schemas`) | `schemas/src/2025.10/format.json`, `resolver.json` and per-value schemas, published at `https://www.designtokens.org/schemas/2025.10/format.json`; the test suite is run against them with ajv. | same repository and commit, `schemas/` | as above | No (schemas, not token files). Useful as a cross-check of what `Strict` should reject; a JSON Schema validator cannot enter the core (no dependencies), and a test-only one would need its own licence check, so none is proposed. | No. |
| Terrazzo parser tests | `packages/parser/test/*.test.ts`: about 25 files organized by spec area ("7 Alias", "8.7 Number", `$extends`, `$root` tokens, JSON `$refs`, one per type), with the token JSON written inline as TypeScript object literals; plus 33 JSON files under `packages/parser/test/fixtures/` (mostly Resolver Module sets, two `$ref` fixtures). | [terrazzo `packages/parser/test` at `f4418d2`](https://github.com/terrazzoapp/terrazzo/tree/f4418d2818c3f89f791dc8bd3e7eafe6e77dd6c2/packages/parser/test) | MIT ("Copyright (c) 2021 Drew Powers") | Not as files: inline object literals are not token-file text. Port selected cases as AmberIndex tests with attribution (MIT allows it with the notice), skipping those that pin Terrazzo behavior AmberIndex does not follow (A05, A07, A11, A15, and the `boolean`, `string` and `link` types). | No (inline cases are serialized by the test, not real formatting). |
| Terrazzo real-world fixtures | Large DTCG files used by plugin tests: `packages/plugin-vanilla-extract/test/fixtures/github-primer-legacy/github-primer.tokens.json` (167 KB, GitHub Primer tokens, with `$schema` and `$extensions.modes`), `packages/plugin-vanilla-extract/test/fixtures/figma-sds-legacy/figma-sds.tokens.json` (54 KB, Figma Simple Design System), `packages/cli/test/fixtures/format/input.json` (17 KB, ends with LF; `want.json` beside it has no trailing newline), and smaller `tokens.json` files under the `plugin-css`, `plugin-tailwind` and `plugin-token-listing` fixtures; about 160 JSON files across `packages/*/test`. | same Terrazzo commit, paths as listed | MIT (Terrazzo; each package carries an MIT `LICENSE`). The Primer and SDS content comes from upstream projects whose GitHub licence metadata is also MIT (`primer/primitives`, `figma/sds`). | No (they contain Terrazzo-only and legacy constructs, not spec verdicts). | **Yes**, the best external source of large real-world files for the round-trip corpus (T01.6.2). Keep both the Terrazzo and the upstream MIT notices. Their legacy and non-standard forms are exactly what lenient round-tripping must survive. |
| Style Dictionary tests | DTCG coverage lives inside JavaScript tests (for example `__tests__/utils/convertToDTCG.test.js` and the reference tests under `__tests__/utils/reference/`). The JSON fixtures in `__tests__/__tokens` and `__tests__/__json_files` use Style Dictionary's own pre-DTCG format (`value` and `type` without `$`), plus a few `.jsonc` and `.json5` files. No DTCG conformance set. | [style-dictionary (main, package version 5.8.0)](https://github.com/style-dictionary/style-dictionary) | Apache-2.0 | No (not DTCG files). | No for DTCG content; at most a model for hand-made lenient-JSON edge cases. |

A third-party implementation (a Rust DTCG runtime found by web search) reports running a vendored copy of the 2025.10 suite pinned to a commit; that claim is unverified, but it shows the suite is meant to be consumed that way.

### Running the official suite against AmberIndex (input for T02.10.2)

- **Drive it from the manifests.** Positive fixtures: load in default and in `Strict` mode and expect no error-severity `TokenError` (this needs root `$schema` accepted, A09). Negative fixtures: expect at least one error-severity `TokenError` under `Strict`. Default mode differs only for `metadata/type-unknown.json` and `metadata/unsupported-dollar-property.json`, which give warnings by default (A29, A09).
- **Assert the reason, not just the verdict.** The suite says only valid or invalid, so AmberIndex keeps an expected-error-kind table beside the vendored files; a negative fixture that fails for the wrong reason is then caught. Several negatives are invalid for more than one reason (for example `json-pointer-space-in-path.json` and `json-pointer-double-slash.json` also point at paths that do not exist, A06).
- **Known gaps until Phase 10, listed, never skipped silently.** Of the 127 Format negatives, 45 are Phase 02's (group 4, metadata 9, numbers 2, token-name 3, and 27 of the 39 in `references/`). The other 82 need value validation that v1 keeps raw: the 70 type-folder negatives (borders 6, colors 20, cubicBezier 4, dimensions 4, durations 3, fontFamily 2, fontWeight 4, gradients 4, shadows 7, strokeStyles 6, transitions 3, typography 7) and 12 reference negatives (`composite-*` (4), the four `*-curly-brace-in-subvalue`, `gradient-ref-to-non-gradient-stop`, `json-pointer-incomplete-dimension`, `json-pointer-type-mismatch`, `stroke-dashArray-ref-wrong-type`). They become Phase 10 acceptance tests.
- **Copy bytes from git objects, not from a Windows checkout.** Upstream stores the fixtures with LF endings; a `core.autocrlf=true` working tree rewrites them to CRLF (observed while preparing this matrix). Export with `git archive` of the pinned commit, or clone with `core.autocrlf=false`. The repository's `.gitattributes` already marks `tests/**/Fixtures/**` as `-text`, so vendored bytes then stay as committed.
- **Record provenance.** Each vendored or corpus file gets its source, commit and licence in the corpus inventory (T01.6.2).

### Where the answer is recorded

The design doc's open question is answered in [../../../project_facts.md](../../../project_facts.md) (DTCG spec, "DTCG conformance tests"), which summarizes this section.
