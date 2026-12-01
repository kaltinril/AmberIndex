# Phase 07: Live token sets: handles, change events and hot reload

> **Status**: Complete

**Goal:** A game or tool reads token values every frame through cached handles, reloads files (from a watcher on desktop or a stream on web and mobile), switches the override stack, and gets change events for exactly the values that changed, while a broken reload never throws and handles keep their last good value.

**Design doc:** Requirements 3 (cached handles), 5 (hot reload with change events), 7 (switching the stack raises change events for exactly what changed); "Errors never throw during a reload"; Design, core types `TokenHandle<T>`, `TokenFileWatcher`; API sketch; Threading; Testing, Change events.

**Depends on:** Phase 02 (TokenSet, resolved snapshot, errors).

**Can run in parallel with:** Phase 03 (writer), Phase 10, Phase 16. Phase 08 (first prerelease and consumer spike) needs this phase.

**Why an extra phase:** the six owner-listed phases cover read and write but not the live half of the design doc, which every runtime consumer needs (FRB2 runtimes: "read values by path every frame, hot reload"; AnimationEditor: "reload on change").

## Scope

- Typed handles (`Single`, `Double`, `Int32`, raw) that update in place and raise their own `Changed` event.
- `Reload(layerIndex, stream)`, layer stack changes (add, remove, replace, reorder), and in-process document edits from Phase 03, each re-resolving and diffing old and new snapshots.
- A set-wide `Changed` event listing every changed path with old and new values, and an `Errors` event and list.
- `TokenFileWatcher` that only flags files, and `ApplyPendingChanges()` that does the work on the caller's thread.

### Out of scope

- Typed handles for `dimension`, `duration`, `color` and the other official types (Phase 10 adds them), and `Boolean`/`String` handles for the non-standard types (Phase 18, Future).
- Generated typed wrappers over handles (`GameTokens.Enemy.Speed`, Phase 09).
- Watching in the browser: unsupported (`[UnsupportedOSPlatform("browser")]`); web uses `Reload`.
- Network or custom-channel transport for reloads; consumers bring their own stream (design: "Web or custom channel: reload directly").

## Features

### F07.1 Typed handles

- [x] T07.1.1 Write the failing tests (change events): `tokens.Single("Enemy.Speed").Value` returns the resolved value; creating a handle for a missing path throws (typo fails at startup); creating a `Single` handle for a token whose type is not `number` (for example a `color`) throws; repeated calls for the same path and type return the same handle instance (or equivalent cheap object, per decision); raw handle for a `color` token. **Accept:** red.
- [x] T07.1.2 Implement `TokenHandle<T>` reading from the current snapshot with no lock on the read path. **Accept:** tests green; an allocation test shows `handle.Value` allocates zero bytes; a microbenchmark number is recorded for Phase 14.

### F07.2 Snapshot diff

- [x] T07.2.1 Write the failing tests (change events): diffing two snapshots yields exactly the changed paths with old and new values; a change in an alias target reports the target and every token that resolves through it; a text change that alters no resolved value (whitespace, description-only per decision, reordering) yields nothing; added and removed paths are reported with a missing old or new value. **Accept:** red; assertions compare the full set, never "contains".
- [x] T07.2.2 Implement the diff over resolved snapshots (not text). **Accept:** tests green.
- [x] T07.2.3 Pin how raw values compare (change events): write the failing tests first, then make them pass. A raw-typed token (for example a `color` or `shadow`) whose value text changes only in insignificant whitespace or comments raises no change; a change to its JSON structure or any member value raises one, with old and new raw values; `-0` and `0` compare equal (`project_decisions.md`, Architecture, raw lookup line; object model section 6). **Accept:** red, then green; assertions compare the full change set.

### F07.3 Reload from a stream

- [x] T07.3.1 Write the failing tests (change events): `Reload(0, newStream)` raises set `Changed` once with all changes, then per-handle `Changed(old, now)` for affected handles, on the caller's thread; a reload with bad JSON, a deleted token or a new circular alias does not throw, keeps each affected handle at its last good value, and raises `Errors` with the problems; fixing the file clears the errors and raises changes relative to the last good values. **Accept:** red.
- [x] T07.3.2 Implement `Reload` with an atomic snapshot swap and event ordering decided in Decisions (set event before or after handle events). A reload creates a new document state with a bumped `Version`, because `TokenDocument.ReplaceText`'s stale-span guard relies on `Version` changing with every state. **Accept:** tests green.
- [x] T07.3.3 Specify and test re-entrancy: an event handler that calls `Reload` or reads values sees the new snapshot and does not deadlock. **Accept:** test green.
- [x] T07.3.4 Pin that the set-wide `Errors` event (`ErrorsChanged` in the public API draft) fires when only warnings change (change events): write the failing tests first, then make them pass. A reload that adds, removes or changes only warning-severity findings (for example a new duplicate key or a removed `"comment"` member) and no resolved value raises the errors event once, carrying the whole current list, and no `Changed` event; a reload that changes neither raises nothing (`project_decisions.md`, Diagnostics and `Strict`). **Accept:** red, then green; assertions compare the full error list.

### F07.4 Layer stack changes

- [x] T07.4.1 Write the failing tests (change events): every stack change re-merges the layers and then re-resolves aliases, as the Resolver Module defines (§6.2, §6.3; D-05), so an alias in the base that now resolves through a new override is reported too; adding `Hard.tokens.json` raises exactly the overridden paths; removing it raises them back; replacing the whole stack in one call raises one combined event; reordering layers raises what changed; a change that alters nothing raises nothing. **Accept:** red.
- [x] T07.4.2 Implement `AddLayer`, `RemoveLayer`, `SetLayers` (one atomic change) and `MoveLayer` on the live set. **Accept:** tests green.

### F07.5 In-process edits raise events

- [x] T07.5.1 Write the failing tests (change events): a Phase 03 value edit on a document in a live set raises the same events a reload with the edited bytes would; a rename raises removal and addition (or a rename event, per decision) and existing handles to the old path behave per decision. **Accept:** red; requires Phase 03 value edits.
- [x] T07.5.2 Implement edit notifications from documents to their sets. **Accept:** tests green.

### F07.6 File watcher and ApplyPendingChanges

- [x] T07.6.1 Write the failing tests: pure unit tests with a fake watcher source show `ApplyPendingChanges()` re-reads flagged layers only, raises events on the calling thread, and is a flag check when nothing is pending; integration tests (`[Trait("Category","Integration")]`, waiting on a signal with a timeout, no sleeps) show a real file change is flagged, including editors that save by writing a temp file and renaming. **Accept:** red.
- [x] T07.6.2 Implement `TokenFileWatcher(tokens, directory)` mapping files to layers, flagging only, with debounce of rapid saves, and `[UnsupportedOSPlatform("browser")]`. **Accept:** tests green; the browser-wasm smoke build compiles without calling it.
- [x] T07.6.3 Handle a file that is temporarily locked or half-written: the read fails as a `TokenError`, and the layer is read again when the watcher next flags it (QA on PR #46, S2: never retried on every apply). **Accept:** integration test green.
- [x] T07.6.4 Keep hot reload working without the watcher, for runtimes where `FileSystemWatcher` is missing or unreliable (the browser, and Unity's WebGL, mobile and console players): nothing outside `TokenFileWatcher` references it, and a test drives the full reload-and-events path through `Reload(layerIndex, stream)` alone. Decide and document what constructing a `TokenFileWatcher` does on a runtime where it cannot work (throws clearly, never silently never fires). **Accept:** test green; decision in this phase's Decisions; the Unity smoke check (F16.5) reloads through `Reload`.

### F07.7 Thread safety

- [x] T07.7.1 Write the failing tests (change events): concurrent readers on several threads during repeated reloads always see a complete old or new snapshot, never a mix (stress test with a fixed iteration count and a timeout). **Accept:** red until snapshot publication is correct.
- [x] T07.7.2 Implement and document the threading contract from T01.3.4 in XML docs. **Accept:** tests green; `platform-compat` review done.

### F07.8 Platform coverage

- [x] T07.8.1 Run the suite on the `net48` `netstandard2.0` host (integration tests where the OS allows). **Accept:** green.
- [x] T07.8.2 Extend the AOT smoke: create handles, reload from a stream, print change events. **Accept:** zero warnings, expected output.

## Done when

- Handles, reloads, layer switches and in-process edits raise exactly the changed paths with correct old and new values, and nothing for unchanged values.
- A broken reload never throws; handles keep last good values; `Errors` reports the problem and clears when fixed.
- `handle.Value` and `ApplyPendingChanges()` with nothing pending allocate nothing (measured).
- Full `dotnet test` green on `net10.0` and the `net48` host (integration tests in CI on Windows, Linux, macOS); AOT smoke green; `CHANGELOG.md` updated.

## Decisions

- Chose to diff resolved snapshots, not text, because the design doc requires that "a file change that alters no resolved value raises nothing".
- A `$description`-only change raises no value event; tools that care (the editor) observe document edits directly.
- `SetLayers` (T07.4.2) must build one snapshot for the whole new stack, never call `AddLayer` per document: each `AddLayer` re-resolves every layer (F02.8), and a pointer step that fails checks every layer's written group for data (`WrittenGroup.HasData`), so adding layers one at a time costs quadratic work in the layer count (QA on PR #39, N5).
- A handle whose path a reload removes keeps its last good value and reports an error until the path returns (public API draft, accessor table).
- F07.1 handles, decided by recommendation where the plan and the draft were silent:
  - Creating a handle validates through the matching `Get*` (`GetSingle`, `GetDouble`, `GetInt32`, `GetRaw`), so it throws exactly what the draft's accessor table gives `Get*` and handle creation alike, every time it is asked, also for a path whose handle already exists. A token in error with a last good value gets a handle reading that value, in error, its `State.Error` the entry `Errors` holds at its path.
  - The snapshot carries the handle-state table (object model section 6): one column per handle type, indexed by the handle's slot, each entry value, error and generation together, so `State` is one volatile read of the set's snapshot plus one array read, with no lock and no allocation (measured by `Allocation.Least`; `benchmarks/README.md` records about 0.8 ns). A new handle publishes the same state with one more entry; every rebuild refreshes every handle, and one that can no longer read a value keeps its previous value and error until F07.3 adds the handle errors (`ConversionFailed`, a removed path).
  - `TokenSet` becomes `partial`; handles live in `TokenSet.Handles.cs`, so the parallel accessor work (Phase 10) and TokenSet-level edits (F03.7) touch different code.
- F07.2 diff, decided by recommendation where the plan and the object model were silent:
  - The diff (`Resolving/SnapshotDiff`) walks the two merged views together by name and compares each token's value as a read returns it: its own, or the last good value the set carries while it is in error, so a token that breaks raises no value change and one that comes back raises a change only if its value differs from the last good one (object model section 6). A token with no value on either side counts as absent, so a new token that is in error from the start is not `Added` until it has a value.
  - Two values are the same when kind and type match and the number is equal (`-0` equals `0`), or, for a raw value, when its JSON is the same with insignificant whitespace and comments removed: token by token, strings by decoded text (`"srgb"` equals `"srgb"`), numbers inside by value. Member order counts, as the decided rule removes only whitespace and comments.
  - A group at a token's path in the new state removes the token and adds the group's tokens. Changes come in the new state's listing order, then removed paths in the old state's order.
- F07.3 reload, decided by recommendation where the plan and the draft were silent:
  - Every change to the set (`Reload`, and `AddLayer` too) builds the next state under the writer lock and publishes it with one write; its events fire after the lock is released, on the caller's thread: the set-wide `Changed` (only when a resolved value changed), then each handle whose value changed (`Changed(old, now)`), then `ErrorsChanged` (only when `Errors` differs by `TokenError` equality, warnings included). A handler may read or change the set (T07.3.3). The set computes its diff only when `Changed` has a subscriber.
  - `Reload` keeps the layer's document instance: the new content becomes its next version (`Version` + 1, load options kept). Content that is not valid JSON becomes the document's content all the same, because its bytes must save back, and the set keeps resolving that layer's last content that read as JSON in its place (QA on PR #46, B1; design: "if a reload breaks a token (bad JSON ...) handles keep their last good value"): its tokens keep their values for handles and queries, in error with the layer's `MalformedJson` (or other unreadable-content error), nothing falls through to a lower layer, and nothing is removed and added again. That layer's resolution findings are not listed meanwhile, since they would count lines in text the document no longer holds. A layer never read has no last good content and adds nothing. A stream that throws `IOException` is `ReadFailed` (new kind, listed with the layer until the layer is read again) and the document keeps its content.
  - Handle errors (the draft's handle table, default "listed"): a handle whose path no longer names a token keeps its last good value and `Errors` lists `PathNotFound` at the path until it returns; one whose token's value it cannot convert lists `ConversionFailed` (new kind: an `Int32` handle on `1.5`, a `Single` handle beyond `float`), or `TypeMismatch` when the token's type changed. These entries have no position and no layer, come after the document errors, and one entry serves every handle at the path; a token in error that still has its last good value keeps reporting its own error.
- F07.4 stack changes: `AddLayer`, `RemoveLayer`, `SetLayers` and `MoveLayer` each build one state for the whole new stack (so `SetLayers` resolves once, N5) and raise one set of events. `SetLayers` checks every document (no null, no repeat, none in another set) before it changes anything, keeps a document already in the stack, and frees the ones it leaves out; `RemoveLayer` frees its document. A layer's read failure travels with its document, and its errors' `LayerIndex` follows a move, so a move of a layer with errors changes `Errors`.
- F07.5 edits: an applied edit to a document in a set resolves the set again and raises what a reload with the edited bytes would; a refused edit, or one that changes no text, raises nothing. The edit methods take the document's lock through a struct scope (`EditLock`) that releases it before telling the set, so the set's events fire with no document lock held (a handler may edit again) and the lock order stays set lock, then document lock (`Reload`). A rename (F03.7, the writer's) raises what its text change resolves to: the old path `Removed` and the new one `Added`, and a handle to the old path keeps its last good value with `PathNotFound` (`EditEventsTests`); a rename or move commits the set once for every layer it changed, its events raised after every lock is released.
- F07.6 watcher, following the public API draft 1.9 and section 3:
  - The set never opens a file: a change source registers, per document, how to open its new content (`Watch`, a `Func<Stream>`), and flags it from any thread with one `Interlocked` exchange and no lock (keyed by document, so moves and removals cannot misdirect a flag). `ApplyPendingChanges()` re-reads the flagged documents still in the stack, on the caller's thread, and commits once; with nothing flagged it is one volatile read and allocates nothing (measured). Content equal to the document's bytes is no change (no new version, no event). Rapid saves coalesce into one flag, the watcher's debounce.
  - Every flagged source is read before any is applied, and any exception a source throws while it is opened or read, except the runtime's fatal ones, is `ReadFailed` (QA on PR #46, S3; the same rule for `Reload`'s stream, S4, so `InvalidDataException` and `ObjectDisposedException` are read failures too). A failed or half-written layer is not re-flagged: it is read again when its source flags it next, which a watcher does on the file's next change, rename or create (T07.6.3; S2), so a layer that stays unreadable costs nothing per apply. An apply that replaces no document and changes no read failure commits nothing (no new generation, no event). Half-written content becomes the document's content while the set keeps the layer's last good tokens (B1).
  - `TokenFileWatcher(tokens, directory)` maps layers by `TokenDocument.SourcePath` (new, from the new `TokenDocument.LoadFile` or `TokenLoadOptions.SourcePath`, never opened by a load), normalized with `Path.GetFullPath` and compared ordinal-ignore-case on Windows and macOS, ordinal elsewhere; it watches subdirectories, flags on change, create, delete and rename (an editor's write-then-rename save), and picks up layers added later. It rebuilds each event's path from the watched directory and the event's relative name, because a watcher may report the full path in another form (macOS reports `/private/var` for `/var`). A missing directory throws `DirectoryNotFoundException`, no mapped layer `InvalidOperationException` (it would never fire), and on a runtime that cannot watch files `FileSystemWatcher`'s `PlatformNotSupportedException` comes through: the constructor throws clearly, never silently idles (T07.6.4). It carries `[UnsupportedOSPlatform]` for `browser`, `ios` and `tvos`; the netstandard2.0 build suppresses CA1418 for those names, which only the net10.0 build can check.
  - Nothing outside `TokenFileWatcher` references `FileSystemWatcher`, and `Reload(layerIndex, stream)` drives the full reload-and-events path alone (`ReloadTests`). The Unity smoke check that reloads through `Reload` is Phase 16's (F16.5).
- F07.7: `ThreadSafetyTests` runs 400 reloads alternating two contents against four reader threads: a handle's value always matches its own state's generation, a listing never mixes the contents, and the error list is always one content's. Publication was atomic from F07.1 (one reference write of an immutable state), so the test pins the contract rather than going red first. The threading contract (public API draft 4) is in `TokenSet`'s XML docs; T07.7.2 stays open until the `platform-compat` review its acceptance names is done.
- F07.8: the suite, integration tests included, passes on the `net48` host on Windows (the locked-file test skips elsewhere, where file locks are advisory); its differences from net10.0 are the visible allocation-test skips and the target-specific tests that predate this phase. The Native AOT smoke creates an `Int32` handle, reloads a layer from a stream and prints the set's and the handle's change events; the publish has no IL2xxx or IL3xxx warnings.
- QA and platform review of PR #46, decided as recommended:
  - Re-entrant changes (S1): a change a handler makes while its set's events are being delivered on that thread is queued behind them (a per-thread list of the sets being delivered); the outermost delivery drains the queue in order, so events arrive set, handles, errors for one generation, then the next. Changes on other threads still raise on their own thread. If a handler throws, the exception propagates and the queued events of that thread are dropped (the states are already published).
  - The watcher: it creates its `FileSystemWatcher` before registering anything with the set and disposes it if the rest of construction fails; it subscribes to `Error` (lost events) and then flags every mapped layer; `Renamed` flags both the old and the new name; its event handlers never throw on the watcher's thread (an unnormalizable `SourcePath`, which `Path.GetFullPath` rejects on net48 for some characters, is skipped, also at construction); it carries `[SupportedOSPlatform("maccatalyst")]` beside the browser, iOS and tvOS exclusions; `Dispose` removes its layers' pending sources, and a document leaving the set (`RemoveLayer`, `SetLayers`) takes its source with it. `LoadFile` opens the file with the opener's sharing (`ReadWrite | Delete`).
  - `FileSystemWatcher`, `Thread`, both `Timer` types and every `Task.Run` overload are banned in the core (`BannedSymbols.txt`, THREADS); `TokenFileWatcher` carries the one scoped `#pragma warning disable RS0030`, for `FileSystemWatcher` (project_decisions.md, Architecture).
  - An applied edit costs one resolve of the set (F07.5): the price of current queries, handles and events. The edit's own checks still resolve nothing; `LayerEditTests` bounds an edit at about one resolve of the layers.
  - Deferred (N7): `TokenDocument.Changed` and `IsDirty` from the public API draft (1.1) are not built; the editor tracks `Version`, and a document in a set reports its changes through the set's events. They come when a consumer needs them.
- Handle identity and event order follow the public API draft (F01.3): a handle is a cached reference to one path, and within one write the set-wide event fires before the per-handle events, each carrying the snapshot `Generation`.

## Open questions

None. Decided by recommendation (recorded in Decisions above and in `plan/done/phase-01-appendix/public-api-draft.md`).
