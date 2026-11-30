# Phase 03: Write and edit

> **Status**: In Progress

**Goal:** A consumer saves a `TokenDocument` back to the DTCG file it came from byte for byte, and makes value and structural edits that change only the text they affect, with every edit atomic and refused if it would leave invalid JSON or a dangling alias.

**Design doc:** Requirements 6, 9 (byte-identical round trips); Writing token files (whole section, including build order); Design, `TokenDocument` ("raw JSON text kept for in-place edits"; "`Save` writes it back"); Testing, Round trips and Edits.

**Depends on:** Phase 02 (document tree with spans, alias and reference index, resolver).

**Can run in parallel with:** Phase 07 (live token sets) and Phase 10 (more value types) once Phase 02 is done. Value edits (F03.2 to F03.4) come first; structural edits (F03.5 to F03.8) can be built alongside the editor work (Phase 04, and Phase 19 where structural editing in the UI now lives), as the design doc's build order asks ("structural edits with the editor panel").

## Scope

- Untouched save: load then save returns the exact input bytes (indentation, key order, number formatting, line endings, BOM, comments under the lenient policy).
- Value edits (`SetValue`, `$description`), replacing only the value's text.
- Structural edits: add, rename, move and delete tokens and groups, with new text copying its neighbours' formatting, and alias rewriting across the file and other loaded layers.
- Atomicity: an edit that would leave invalid JSON or a dangling alias is refused with an error and the document unchanged.
- Creating a new, empty document with sensible default formatting (needed by the editor's "New file" and by Phase 05).

### Out of scope

- Re-serializing a whole file, pretty-printing or "format document": never (design: "the library never re-serializes a whole file").
- Change events raised by edits (Phase 07 wires document edits into `TokenSet` events).
- Typed edits for `dimension`, `duration`, `color` and the other official types (Phase 10); until then those, and non-standard types such as `boolean`/`string`, are edited as raw JSON text.
- Editing DTCG Resolver Module documents (Phase 17).

## Features

### F03.1 Byte-identical untouched save

Load then save with no edits returns the exact bytes (design: "Untouched round trip is byte-identical").

- [x] T03.1.1 Write the failing tests (round trip): every file in the corpus planned in T01.6.2 (CRLF, LF, mixed endings, tabs, 2 and 4 spaces, BOM, no trailing newline, `1e3`, `-0`, `1.50`, comments, trailing commas, `$extensions`, unknown members, plain `"comment"` members, unknown and non-standard types such as `boolean` and `string`, duplicate keys per D-07) loads and saves byte-identical, compared as raw bytes, never as parsed JSON. **Accept:** red (no `Save` yet). Done: `RoundTrip/SaveRoundTripTests.cs` over every fixture, vendored ones included, in both modes and from bytes, a stream and a string, plus unreadable inputs; the corpus plan's two unloadable fixtures are inline cases instead, because the shared fixture helpers parse every fixture.
- [x] T03.1.2 Implement `Save(Stream)`, `ToUtf8Bytes()` and `ToString()` writing the retained source bytes. **Accept:** all round-trip tests green.
- [x] T03.1.3 Add a corpus-drift guard: a test fails, naming the fixture, if any fixture's bytes changed on disk (for example an editor converted endings), and never rewrites a fixture itself. **Accept:** verified by modifying a fixture copy and observing the failure.

### F03.2 Value edits

`SetValue(path, value)` and `$description` edits replace only the value's text at its position (design: "Value edits replace only the value's text at its position").

- [ ] T03.2.1 Write the failing tests (edit before/after): one before/after file pair per case, compared byte for byte: `SetValue("Enemy.Speed", 140)` over `120`; a `float`, `double` and `int`; a `$description` with characters that need escaping; setting a value to an alias (`"{Enemy.Base}"`); setting a raw value for a `color` token and for a non-standard `boolean` token; setting a token whose value is defined via `$extends` (the edit lands on the defining text per T02.6.2); adding, changing and removing `$description`; CRLF files keep CRLF. **Accept:** red. Done for `number` values (the `int`, `long`, `float` and `double` overloads, over a number, an alias and a `$root` token, in CRLF, CR-only, mixed-endings and commented files), `$description` (changed with escaping, added to a token, an inline token and a group, removed as a first and a last member), an alias (`SetAlias`) and raw `color` and `boolean` values (`SetRawValue`, including a multi-line value written with the file's CRLF); pairs in `Fixtures/Edits/`, each LF pair also run as CRLF, CR, BOM and tab variants (`Support/EditPairs.cs`). The `$extends` case waits for F02.6: until `$extends` resolves, a token inherited through it has no path in the document.
- [x] T03.2.2 Implement the text-splice engine: replace one span, shift later spans, re-index without a full re-parse where possible, else re-parse and verify spans. **Accept:** before/after tests green; untouched bytes before and after the edit are identical (a helper asserts the diff is confined to the expected region). Done: `Writing/TextSplice.cs` and `TokenDocument.ReplaceText`; every edit re-reads the edited text (Decisions); the helper is `Support/EditAssert.cs`.
- [x] T03.2.3 Implement number formatting per D-08 (invariant culture, shortest round-trip, `netstandard2.0` parity). **Accept:** tests for `0.1f`, `1e21`, `-0`, `NaN`/infinity refused (not representable in JSON).
- [x] T03.2.4 Refuse edits that do not fit: a string value on a `number` token, an alias that would create a cycle, an alias to a missing path, an unknown path. **Accept:** each refusal returns a `TokenError` with the right kind and leaves the document bytes unchanged (asserted byte for byte). Done for `SetValue` with a number: a token of another type or with a `$ref` value (`TypeMismatch`), a token left with no type (`MissingType`), an unknown, empty, malformed or group path (`PathNotFound`), a duplicated path (`DuplicateKey`, D-07) and NaN or infinity (`NumberOutOfRange`). The token's current type comes from Phase 02 type determination, so an alias that gives no type refuses with the kind of the error its chain stops at (`CircularAlias`, `MissingAliasTarget`, `AliasToGroup`, `InvalidAliasSyntax`, or `MissingType` for a `$ref` target, F02.5, or a type through `$extends`, F02.6). `SetRawValue` refuses a value that is not a number on a `number` token (`TypeMismatch`) and one beyond `double` (`NumberOutOfRange`); `SetAlias` and a raw alias refuse a cycle (`CircularAlias`), a missing path (`MissingAliasTarget`), a group (`AliasToGroup`), a malformed target (`InvalidAliasSyntax`) and a target of another type than the token's own `$type` (`TypeMismatch`).

### F03.3 Edit atomicity and results

Every edit call either fully applies or leaves the document unchanged (design: "Edits are atomic per call").

- [x] T03.3.1 Write the failing tests (edit before/after): a refused edit leaves bytes, model, error list and version unchanged; a successful edit increments a document version; an edit result carries the error when refused. **Accept:** red.
- [x] T03.3.2 Implement the edit result type and document versioning, and post-edit validation (re-parse of the changed region must be valid JSON and must not introduce a dangling alias). **Accept:** tests green. Done: `TokenEditResult`, `TokenDocument.Version`, the re-read of the whole edited text (refusing text that no longer reads as a document), and the dangling-alias check (Decisions), which `SetAlias` and `SetRawValue` run after the splice and before the new version is published. Aliases from other loaded layers join the check with `TokenSet` (F02.8), and `$ref` pointers with F02.5.
- [x] T03.3.3 Decide the API shape for refusal: return a result (`TokenEditResult`) versus `bool TrySetValue(..., out TokenError)`. **Accept:** decision recorded in Decisions; matches the exception contract from T01.3.3 (refused edits are content problems, so they do not throw). Decided: a returned `TokenEditResult`, a sealed class (`project_decisions.md`, Architecture).

### F03.4 Formatting inference for new text

New entries copy the indentation and line endings of their neighbours (design: "New entries copy the indentation and line endings of their neighbours").

- [x] T03.4.1 Write the failing tests (edit before/after): infer indent unit and depth, newline style, colon spacing (`"a": 1` vs `"a":1`), and whether the file is compact or expanded, from fixtures of each style; a single-line `{}` group gaining its first child. **Accept:** red. The tests assert the inferred profile, not edited bytes, because no writer exists yet; the byte-level case of a single-line `{}` gaining its first child is carried into T03.5.1.
- [x] T03.4.2 Implement a formatting profile computed per document and per insertion point (nearest sibling wins over file default). **Accept:** tests green.

### F03.5 Add tokens and groups

- [x] T03.5.1 Write the failing tests (edit before/after): add a token with `$type`, `$value` and optional `$description` at the end of a group, at a given position, into an empty group (including a single-line `{}` group in an expanded file, which opens onto its own lines per F03.4), into a new nested group path (creating intermediate groups), into the root; trailing-comma files keep their style; adding an existing path is refused. **Accept:** red. Done: `Writing/AddEditTests.cs`, with pairs for each case plus compact, inline-sibling, commented (at the end and at a position), mixed-endings and tab-indented CRLF files, each LF pair also run as CRLF, CR, BOM and tab variants.
- [x] T03.5.2 Implement add for tokens and groups, writing new member text with `Utf8JsonWriter` fragments formatted by F03.4. **Accept:** tests green; the added text re-parses to the expected model. Done: `TokenDocument.AddToken` (two overloads) and `AddGroup`, writing through `Writing/NewMemberText.cs` and `Writing/MemberWriter.cs` with the internal `JsonText` writer rather than `Utf8JsonWriter` (Decisions).

### F03.6 Delete tokens and groups

- [ ] T03.6.1 Write the failing tests (edit before/after): delete the first, middle and last member (comma handling); delete the only member; delete a group with children; delete a token another token aliases (refused, dangling alias), including an alias from another loaded layer; delete a token referenced by a `$ref` or `$extends` (refused). **Accept:** red. Done in `Writing/DeleteEditTests.cs` for one document: first, middle, last and only member, a group with children (one that aliases inside itself too), trailing-comma, single-line and commented files, `$root` and `$ref` tokens, and refusals for whole-value, `$root`, group, cyclic and composite sub-value aliases; each LF pair also runs as CRLF, CR, BOM and tab variants. An alias from another loaded layer waits for `TokenSet` (F02.8); a `$ref` pointer or `$extends` naming the deleted item waits for F02.5/F02.6, which give the resolver those references to check.
- [x] T03.6.2 Implement delete with surrounding-whitespace and comma rules that leave the neighbours' formatting intact. **Accept:** tests green.

### F03.7 Rename and move with alias rewriting

Renaming or moving a token or group rewrites every alias that points at it, in the same file and in other loaded layers (design: "Renaming or moving a token rewrites every alias that points at it").

- [ ] T03.7.1 Write the failing tests (edit before/after): rename a token, and every `{old.path}` in the file becomes `{new.path}`; rename a group, and aliases to all of its descendants are rewritten; move a token to another group; aliases inside raw composite values (recorded by T02.4.3) are rewritten; `$ref` pointers and `$extends` references to the moved item are rewritten; aliases in a second layer document are rewritten; renaming onto an existing path is refused; a rename that would produce an invalid name is refused. **Accept:** red.
- [ ] T03.7.2 Implement rename and move as a `TokenSet`-level operation that edits several documents. **Accept:** tests green.
- [ ] T03.7.3 Make a multi-document edit atomic: if any document's edit fails, no document changes. **Accept:** test injects a failure in the second document and asserts both are unchanged byte for byte.

### F03.8 Metadata edits

The editor needs to set `$type` when adding tokens and may need to toggle `$deprecated`; the design doc lists only value and `$description` edits, so this feature needs the owner's confirmation before it starts.

- [ ] T03.8.1 Write the failing tests (edit before/after): set, change and remove `$type` on a token and on a group (re-typing children is re-validated); set `$deprecated` to `true`, to a string, and remove it; `$extensions` content is never altered by any of these edits. **Accept:** red.
- [ ] T03.8.2 Implement the metadata edits through the same splice engine. **Accept:** tests green; a type change that makes a child invalid is refused.

### F03.9 New documents

- [ ] T03.9.1 Write the failing tests (round trip): `TokenDocument.Create()` (default: 2-space indent, LF, trailing newline) saves to `{}` plus newline; adding tokens to it produces the expected golden bytes; the result loads back to the same model. **Accept:** red.
- [ ] T03.9.2 Implement creation with an optional formatting profile (indent, newline). **Accept:** tests green.

### F03.10 Edit safety net

- [ ] T03.10.1 Add a generic invariant check run after every edit test: re-loading the saved bytes produces the same model as the in-memory edited model, and bytes outside the edit region are unchanged. **Accept:** wired into every Phase 03 test through a shared helper.
- [ ] T03.10.2 Add a seeded randomized edit sequence test over the corpus (random value edits, adds, renames, deletes) checking the invariant, using the in-repo seeded generator in `tests/AmberIndex.Tests/Support/` and no new dependency (T01.6.3; `project_decisions.md`, Testing); a failure prints the seed and the edit sequence. **Accept:** runs in the normal suite with a fixed seed list, plus a documented long-run command.

### F03.11 Platform coverage

- [ ] T03.11.1 Run the whole Phase 03 suite on the `net48` `netstandard2.0` host. **Accept:** identical results, including number formatting.
- [ ] T03.11.2 Extend the AOT smoke to edit and save a fixture and compare bytes with a golden file. **Accept:** zero trim or AOT warnings; output matches.

## Done when

- Every corpus fixture loads and saves byte-identical on every test target.
- Every value and structural edit case has a before/after pair proving only the expected text changed.
- Refused edits leave every affected document unchanged, including multi-document renames.
- Full `dotnet test` green on `net10.0` and the `net48` `netstandard2.0` host; AOT smoke green.
- `CHANGELOG.md` `[Unreleased]` and XML docs updated.

## Decisions

- Chose to make rename and move `TokenSet` operations rather than `TokenDocument` operations, because the design doc requires aliases in other loaded layers to be rewritten, and only the set knows the other layers.
- Chose to apply an edit to a token that groups inherit through `$extends` where the token is defined (the base group's text), with the edit result reporting every token path whose resolved value changed so the editor can show the extending groups it affected, rather than refusing the edit or writing an override into the extending group, because the token has one definition in the file, which `$extends` copies into each extending group (spec 6.4.2), refusing would leave inherited tokens uneditable, and reporting the changed paths keeps the wider effect visible. Writing an override into the extending group is not in v1.
- Chose to re-read the whole edited text after every splice rather than shift the later spans in place, because copy-on-write already copies the whole file for each edit, so a re-read keeps the cost linear, gives every span and every finding's line and column their new values with nothing to keep in sync, and is itself the post-edit validation.
- Chose to require a number edit's token to be a `number` token both before and after the edit: before by its own `$type`, else, when its value is a whole-value alias, the type of the token the alias chain ends at, else the nearest group's (spec 5.2.2, matrix A05); after by its own `$type`, else the nearest group's, since the edit replaces the alias with a literal. So an untyped alias to a `color` token inside a `number` group is refused with `TypeMismatch`, not turned into a number. The before type comes from Phase 02 type determination (`TypeDetermination.DeclaringNode` and `TokenResolver`): an alias that gives no type refuses the edit with the kind of the error its chain stops at (a cycle `CircularAlias`, a missing or non-token target `MissingAliasTarget`, a group `AliasToGroup`, malformed braces further on `InvalidAliasSyntax`), and a `$ref` target (until F02.5) or a type that comes through a group's `$extends` (until F02.6) with `MissingType`. Malformed braces in the edited token itself name no target, so its type is the literal one (spec 5.2.2) and the edit applies, replacing them.
- Chose to count a number edit as unchanged, applying it with no text change and no new version, only when the current text already says what the new text says: both read as the same `double`, bit for bit, so `1.50` stays for `1.5` but `-0` becomes `0`; and, for the `int` and `long` overloads over a plain integer, the same digits, so `9007199254740992` becomes `9007199254740993`. Compared with the text the overload writes, not the argument, so `SetValue(0.1f)` over `0.1` changes nothing.
- Chose, for the dangling-alias check (T03.3.2), to resolve the document before and after a value edit and refuse the edit when the edited token is left with an alias error of its own (`InvalidAliasSyntax`, `MissingAliasTarget`, `AliasToGroup`, `CircularAlias`, `DependsOnBrokenToken`, or `TypeMismatch` against its own `$type`), when any token that resolved before no longer resolves (an untyped alias takes its target's type, so retargeting it can break a token that aliases it with its own `$type`), or when an alias inside a composite value names no token (the resolver records those without reporting them), rather than checking only the edited token's own alias, because "an edit that would leave ... a dangling alias is refused" covers every alias the edit makes dangle, and pairing tokens by document order (which a value edit never changes) keeps it linear. A token that already had no type (`MissingType`) may keep having none, since the edit does not make it worse; an alias into a chain that is already broken is refused, since the edit would write a dangling chain. A standalone document checks itself; the check covers the other layers once `TokenSet` exists (public API draft, section 3).
- Chose to write new JSON text (strings, names, raw values) with an internal writer (`Writing/JsonText.cs`) that escapes only `"`, the backslash and control characters, not with `Utf8JsonWriter` as T03.5.2 suggested, because `Utf8JsonWriter`'s encoders escape every non-ASCII character by default and surrogate pairs even when relaxed, so a description in another script or with an emoji would not look like the text around it, and its layout would need rewriting to copy the neighbours anyway. A string holding an unpaired surrogate, which UTF-8 cannot encode, is refused as `InvalidUtf8`.
- Chose to accept only strict JSON (no comments, no trailing commas) as `SetRawValue`'s argument, written without its surrounding whitespace and with every line break inside it as its neighbours' line break, and to check it against the token's type only for `number` (a JSON number within `double` range), not against every official type, because only `number` is resolved in v1 (the other official types stay raw until Phase 10) and a value the caller builds has no reason to carry comments that `Strict` would then report.
- Chose to add a new `$description` after a token's last member and, in a group, before its first token or group (else after its last member), and to accept the empty path as the root group for `SetDescription` (as `GetExtraMembers` does), because a group's description reads before its children and a token has no children.
- Chose to make `AddToken`'s `type` nullable (the public API draft has `string type`), so a token added to a typed group, or holding an alias, can leave out `$type` and take its type by spec 5.2.2, as most hand-written token files do; a token that would then have no type is refused (`MissingType`), never guessed.
- Chose to write a new token's members as `$type`, `$value`, `$description` (those given), laid out like the nearest token in the same group (the last one before the position, else the first after: on one line or one member per line, its padding inside the braces, colon spacing, inline gap, indent and trailing comma), and new groups like the container they go into (on one line in a single-line container or a compact file, else one member per line, one document indent unit deeper per level), rather than one fixed style, because the design doc asks new entries to copy their neighbours and a group's tokens are the closest neighbours a new token has.
- Chose to count `AddToken`'s position among the group's tokens and groups only (an earlier duplicate or an unaddressable name is not one), with the member count meaning "at the end", to refuse a position past that count as `PathNotFound` (the caller cannot see the count without reading the document, so it is a content mismatch like an unknown path) and to throw `ArgumentOutOfRangeException` for a negative one (wrong whatever the content), and to refuse an existing name as `DuplicateKey`, a path under a token as `ValueAndChildren` (spec 6.1), a name the spec forbids as `InvalidName` and a `$root` group as `InvalidRootToken`, reusing the kinds the reader reports for the same shapes. Refusals about text that does not exist yet carry line and column 0.
- Chose to delete a member with the one comma that goes with it (its own, else, as the last member without a trailing comma, the previous member's), its line when it has the line to itself, and otherwise the spaces after it, and to turn an object left with only whitespace inside into `{}`, so the neighbours' formatting and trailing-comma style stay as they were. Every comment stays, including one directly above the deleted member or after it on its line, until the open question on comments is answered: keeping one loses nothing, while deleting one could drop a section heading that belongs to the members below it.
- Chose to refuse a delete when any alias outside the deleted item names the item or anything in it (a target equal to its path, or starting with its path and a period, since names hold no period), as a whole value or inside a composite value, even when that alias is already broken, and to allow aliases between members of a deleted group, because the design doc refuses an edit that would leave a dangling alias, and an alias inside the deleted item goes with it. The check reads the references resolution records, so a composite value with another problem, whose sub-value aliases the resolver does not record (F02.4), is not checked; that gap closes with the composite types in Phase 10.
- Chose to make the internal `ReplaceText` take the version its span came from and throw `InvalidOperationException` when the document has moved on, because a stale span is a bug in the calling code, not a content problem, and could otherwise overwrite the wrong text.

## Open questions

- [ ] Edit refusals need a kind the object model's list (OM 5) does not name: `PathNotFound` was added for an unknown, empty, malformed or group path; a duplicated path reuses `DuplicateKey` (as an error). Recommendation: keep `PathNotFound`. (Putting the kinds back in OM 5's order is registered on T02.3.3.)
- [ ] F03.8: may the writer edit `$type` and `$deprecated` (not listed in the design doc, but the editor needs at least `$type` to add a token)? Recommendation: yes.
- [ ] When a rename would rewrite aliases in a layer document the caller has not asked to save, should the edit still apply in memory to that document? Recommendation: yes, and expose which documents are dirty so the tool saves them all.
- [x] Should deleting a token that others alias be refusable only, or offer an explicit "delete and replace referrers with the resolved value" option? Decided by recommendation: refuse only in v1 (the design doc says refuse); `Delete` refuses with `MissingAliasTarget`.
- [ ] Comment preservation: when a member with a preceding `//` comment is deleted or moved, does the comment travel with it? Recommendation: a comment on the line(s) directly above a member belongs to that member. Until answered, `Delete` keeps every comment (Decisions); move (F03.7) needs the answer.
