# Hot reload and threading

A `TokenSet` is live: reloading a layer, editing a document in it, or adding, removing or moving a layer resolves the set again, updates every handle in place, and raises events for exactly the values that changed. Nothing about content ever throws; a broken file leaves the last good values in place and reports what is wrong.

## Handles for per-frame reads

A handle is a cached reference to one path. Create it once, at startup, and read `Value` every frame: it is a field read, allocates nothing, and always returns the set's current value. `Single`, `Double`, `Int32` and `Raw` return a handle of that type, the same handle each time for a path:

[!code-csharp[](../../tests/AmberIndex.Tests/Docs/HotReloadSnippets.cs#handle)]

Creating a handle throws for a path no token has (`KeyNotFoundException`), so a typo fails at startup instead of at the first reload. After that, `Value` never throws.

## Reloading a layer

`Reload` replaces one layer's content from a `Stream` or a `string` and resolves the set again. It works the same on every platform, so it is the way to reload where there is no file system to watch: the browser, Unity's WebGL, mobile and console players, or new values downloaded at run time.

[!code-csharp[](../../tests/AmberIndex.Tests/Docs/HotReloadSnippets.cs#reload)]

- `Changed` lists every changed path with its old and new value, aliases that follow a changed token included, and each `TokenChange` says whether the path was `Added`, `Removed` or `Updated`. Then each changed handle raises its own `Changed`, and finally `ErrorsChanged` raises with the whole current list if the problems changed.
- A change that alters no resolved value (the same file again, or only whitespace, comments or number spelling) raises nothing.
- `Reload` throws only for mistakes in the calling code: a layer index that does not exist (`ArgumentOutOfRangeException`) or a `null` argument. A stream that fails while it is read is reported as `ReadFailed`, and the layer keeps its content.

## Last good values

When a reload breaks a token (bad JSON, a deleted token, a circular alias), its handle and the `Get` reads keep returning the last good value, `State.IsInError` is set, and `TokenSet.Errors` and `ErrorsChanged` say what is wrong. Fixing the file clears it:

[!code-csharp[](../../tests/AmberIndex.Tests/Docs/HotReloadSnippets.cs#broken)]

## Watching files on the desktop

On platforms with a file system, `TokenFileWatcher` watches a directory for the files the set's layers were loaded from (`TokenDocument.LoadFile`, or a `SourcePath` in the load options) and flags the layers whose files change. It never reads a file or raises an event itself; the game applies the flagged changes on its own thread, once a frame:

[!code-csharp[](../../tests/AmberIndex.Tests/Docs/HotReloadSnippets.cs#watcher)]

Rapid saves coalesce into one change, and an editor that saves by writing a temporary file and renaming it is seen through the rename. A file caught half-written loads as bad JSON, so the set keeps its last good values until the next save. Creating the watcher throws when no layer's file lies inside the directory, so a mistyped directory fails at startup. The watcher is not available in the browser or on iOS and tvOS (`UnsupportedOSPlatform`); use `Reload` there.

The watcher watches the directory's subdirectories too. `new TokenFileWatcher(tokens, directory, includeSubdirectories: false)` watches only the layers whose file lies directly in the directory, and the system needs one file watch for it however many folders lie under it; use it for a large folder, such as a user's home or downloads folder, where watching every subfolder can use up the system's file watches (Linux's inotify limit).

When the system reports lost events (an overflowed buffer, or no file watches left), the watcher flags every watched layer, so the next `ApplyPendingChanges` reads them all, and watches the directory again. After three such reports in a row with no change to a layer seen between them, it flags the layers but keeps watching as it is instead of starting over, so a system out of file watches cannot make it loop; a file in a folder the system could not watch is then not seen. A change to a layer seen, or the directory created again, lets the next report watch again.

## Threading

- **Reads are safe from any thread**, also while another thread changes the set. Every change builds a whole new state off to the side and publishes it in one step, so a read sees either the old state or the new one, never a mix.
- **Events fire on the thread that made the change**, after the new state is published, and before the call that made the change returns: `Reload`, an edit, `AddLayer`, `RemoveLayer` or `ApplyPendingChanges`. A game that reloads and applies on its update thread gets its events there, where it may touch its scene.
- **The watcher's thread only flags.** `ApplyPendingChanges` does the reading, resolving and event raising on the caller's thread; with nothing flagged it is one flag check and allocates nothing.
- AmberIndex starts no threads, timers or tasks of its own, apart from the operating system's file watching inside `TokenFileWatcher`.
