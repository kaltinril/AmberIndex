# /dtcg-review: Review token-handling code or a token file

Reviews either a DTCG token file or AmberIndex C# code for spec conformance and for the writer's preservation rules. Spec questions that need a sourced answer go to the `dtcg-expert` agent.

## Usage
`/dtcg-review <path>`

- If the path is a `.json` / `.tokens` / `.tokens.json` file: review the token file
- If the path is a `.cs` file: review the C# reader, resolver or writer code
- If no path: review all modified files in the current git diff

## Token file checklist

- [ ] Valid JSON; no duplicate keys
- [ ] Every token (`$value`) has a `$type` on itself or a resolvable one on the nearest group
- [ ] Every `{a.b}` alias and `$ref` pointer resolves; no cycles (including through `$extends`)
- [ ] `$extends` and `$root` used as the spec defines them
- [ ] Every `$type` is an official DTCG type; a non-standard type (`boolean`, `string`, a vendor type) is flagged `INFO` and must be kept raw, never resolved
- [ ] Notes and custom data use `$description` or `$extensions`, not a plain member such as `"comment": "..."` (invalid under the spec; a warning by default, an error under `Strict`)
- [ ] Note line endings, indentation and number formats: if the file is a fixture, it must stay byte-exact (`-text` in `.gitattributes`)

## C# code checklist

**Reader and resolver**
- [ ] Uses `Utf8JsonReader` / `JsonDocument`; no reflection serialization
- [ ] Source text and positions are kept for every token, group, member and unknown construct
- [ ] `$type` inheritance walks to the nearest group; an untyped token is a `TokenError`, never guessed
- [ ] Alias chains, `$ref`, `$extends` and layer overrides resolve; circular and missing targets are `TokenError`s with the right path and kind
- [ ] Unknown and non-standard `$type` values (including `boolean`/`string`), `$extensions`, unknown members, comments and trailing commas are preserved; `Strict` rejects what is outside the spec
- [ ] Number resolution is culture-invariant

**Writer**
- [ ] No whole-file re-serialization; an unmodified save returns the exact input bytes
- [ ] A value edit replaces only the value's text; `$description` likewise
- [ ] New entries copy the indentation and line endings of their neighbours
- [ ] Rename/move rewrites every alias that points at the token, in all loaded layers
- [ ] An edit that would leave invalid JSON or a dangling alias is refused and the document is unchanged
- [ ] Inserted strings are correctly JSON-escaped

**Reload and events**
- [ ] No exception escapes a reload for bad content; handles keep their last good value
- [ ] Events list exactly the changed paths with old and new values; nothing when no resolved value changed

## Report format

List each finding as:
`[SEVERITY] file:line - description - suggested fix`

Severities: `ERROR` (wrong value, lost content, changed bytes, or crash), `WARN` (works but fragile), `INFO` (style or convention)
