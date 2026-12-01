# Phase 01 appendix: public API draft

> **Status**: Draft for review (T01.3.1 to T01.3.5)

The complete public surface of the core package, built on the object model ([object-model.md](object-model.md)) and the design doc's *API sketch*. "Design" means [../../../design-token-library.md](../../../design-token-library.md); "R1" to "R9" are its functional requirements; "OM" is the object model appendix; "A" numbers are the adopted conformance matrix rulings; task IDs are in the phase docs. Signatures are illustrative C#, not source. Every member cites its source in a trailing comment. **Decided (X)** follows the owner's answer to decision X (D-0x in [../phase-01-design.md](../phase-01-design.md) F01.8, or owner question Qn); **Decided by recommendation (F01.3)** marks a point the owner left to this appendix; **needs owner approval** marks something no design-doc requirement or phase task asks for, and section 7 gives the default that applies if no answer comes.

Everything is in namespace `AmberIndex`, and every public type is `sealed` unless the text says otherwise. "Absent" is always `null` (a nullable reference or `Nullable<T>`), never a sentinel value.

## 1. Public surface (T01.3.1)

### 1.1 `TokenDocument`

```csharp
public sealed class TokenDocument
{
    /// <summary>Loads UTF-8 JSON from a stream, read fully without seeking; never throws for content.</summary>
    public static TokenDocument Load(Stream utf8Json);                                   // R1; T02.1.2
    public static TokenDocument Load(Stream utf8Json, TokenLoadOptions options);          // R1; D-03; Decided (D-06)
    /// <summary>Loads from a string, encoded once as strict UTF-8.</summary>
    public static TokenDocument Load(string json);                                       // R1; T02.1.2; OM 2
    public static TokenDocument Load(string json, TokenLoadOptions options);
    /// <summary>Loads from UTF-8 bytes, copied into the document.</summary>
    public static TokenDocument Load(ReadOnlySpan<byte> utf8Json);                       // T02.1.2 ("UTF-8 bytes overload")
    public static TokenDocument Load(ReadOnlySpan<byte> utf8Json, TokenLoadOptions options);
    /// <summary>Reads a file and records its full path as SourcePath, so a watcher can map it.</summary>
    public static TokenDocument LoadFile(string path);                                   // T07.6.2, T07.6.4; needs owner approval
    public static TokenDocument LoadFile(string path, TokenLoadOptions options);
    /// <summary>Creates an empty document (<c>{}</c> plus a newline, 2-space indent, LF).</summary>
    public static TokenDocument Create();                                                // T03.9.1
    public static TokenDocument Create(TokenFormatting formatting);                      // T03.9.2

    public IReadOnlyList<TokenError> Errors { get; }                                     // Design TokenError; T02.9.2 (this document alone)
    public int Version { get; }                                                          // T03.3.1 (applied edits and reloads only)
    public TokenLoadOptions Options { get; }                                             // a private copy; needs owner approval
    public string? SourcePath { get; }                                                   // from LoadFile or the options; never opened by Load
    /// <summary>True after an applied edit until the next Save(Stream) or reload.</summary>
    public bool IsDirty { get; }                                                         // Phase 03 Open questions (dirty documents)
    /// <summary>Raised on the editing thread after an edit or reload changes this document.</summary>
    public event Action<TokenDocument>? Changed;                                         // Phase 07 Open questions (tools observe edits)
    /// <summary>Unknown $ properties and note members of the token or group at path, raw, in source order.</summary>
    public IReadOnlyList<TokenMember> GetExtraMembers(string path);                      // T02.2.1, T02.2.5

    public void Save(Stream destination);                                                // Design "Save writes it back"; T03.1.2
    public byte[] ToUtf8Bytes();                                                         // T03.1.2
    public override string ToString();                                                   // T03.1.2; OM 2

    // Value edits; text per Decided (D-08): shortest round-trip, invariant culture, identical on every target
    public TokenEditResult SetValue(string path, double value);                          // Design "Value edits"; T03.2.1
    public TokenEditResult SetValue(string path, float value);                           // T03.2.1 (float-shortest digits)
    public TokenEditResult SetValue(string path, int value);                             // design sketch SetValue(..., 140)
    public TokenEditResult SetValue(string path, long value);                            // D-08 (int and long overloads)
    public TokenEditResult SetAlias(string path, string targetPath);                     // T03.2.1 ("setting a value to an alias")
    public TokenEditResult SetAlias(string path, TokenPath target);
    public TokenEditResult SetRawValue(string path, string json);                        // T03.2.1 (raw color value)
    public TokenEditResult SetDescription(string path, string? description);             // Design "the same for $description"; null removes
    // Structural edits within one document (rename and move are TokenSet operations, Phase 03 Decisions)
    public TokenEditResult AddToken(string path, string type, string valueJson, string? description);            // T03.5.1 (end of group)
    public TokenEditResult AddToken(string path, string type, string valueJson, string? description, int index); // T03.5.1 ("at a given position")
    public TokenEditResult AddGroup(string path);                                        // T03.5
    public TokenEditResult Delete(string path);                                          // T03.6
    // Metadata edits: needs owner approval (F03.8, Phase 03 Open questions)
    public TokenEditResult SetType(string path, string? type);                           // F03.8
    public TokenEditResult SetDeprecated(string path, bool deprecated, string? reason);  // F03.8
}

public readonly struct TokenMember                                                       // T02.2.1, T02.2.5; needs owner approval for the type
{
    public string Name { get; }
    public TokenMemberKind Kind { get; }
    public RawTokenValue Value { get; }
}
public enum TokenMemberKind { UnknownProperty, Note }                                     // OM 1 (UnknownProperty, NoteMember)
```

`Strict` is per document, on its load options (Decided (D-06)). There are no queries on `TokenDocument`: resolved reads go through `TokenSet` (Phase 02 Decisions), so a single file is `new TokenSet()` plus one `AddLayer`. `LoadFile` is a convenience in addition to `Stream` and string input, never instead of it (R1): it does what `Load(File.OpenRead(path))` does and sets `SourcePath` to `Path.GetFullPath(path)`. Edits take string paths only. `IsDirty`, `Changed` and the `AddToken` position overload answer Phase 03 and Phase 07 open questions as those docs recommend (Decided by recommendation (F01.3)).

### 1.2 `TokenLoadOptions` and `TokenFormatting`

```csharp
public sealed class TokenLoadOptions
{
    /// <summary>Promotes every Violation warning to an error; never changes what is parsed, kept or saved.</summary>
    public bool Strict { get; set; }                                                     // Design "Lenient by default"; D-03; Decided (D-06)
    /// <summary>Maximum nesting depth before NestingTooDeep. Default 64.</summary>
    public int MaxDepth { get; set; }                                                    // OM 2; default needs owner approval (Phase 13 owns limits)
    /// <summary>A path for messages and the watcher's mapping, for stream loads; Load never opens it.</summary>
    public string? SourcePath { get; set; }                                              // T07.6.2; needs owner approval
}

public sealed class TokenFormatting                                                       // T03.9.2; needs owner approval for the type
{
    public string Indent { get; set; }                                                   // default "  "
    public string NewLine { get; set; }                                                  // default "\n"
}
```

Plain `get; set;`, never `init`: options are copied at load, so later mutation has no effect. Under `Strict`, Phase 02 also runs the cheap checks on official raw types (JSON kind, enumerated keywords such as the `fontWeight` names), reported as `TypeMismatch`; full validation is Phase 10 (Decided (Q26)). The `Strict` XML docs say so.

### 1.3 `TokenSet`

```csharp
public sealed class TokenSet                                                              // never IEnumerable: LINQ's Single() would shadow Single(path)
{
    public TokenSet();                                                                   // Design sketch

    // Layers (R7; Resolver §6.2, §6.3; Decided (Q14, Q25))
    public IReadOnlyList<TokenDocument> Layers { get; }                                  // R7
    public void AddLayer(TokenDocument document);                                        // Design sketch; T02.8.2
    public void RemoveLayer(int layerIndex);                                             // T07.4.2
    public void SetLayers(IEnumerable<TokenDocument> documents);                         // T07.4.2 (one atomic change, one event)
    public void MoveLayer(int fromIndex, int toIndex);                                   // T07.4.2
    /// <summary>Replaces one layer's content from a stream on the caller's thread; never throws for content.</summary>
    public void Reload(int layerIndex, Stream utf8Json);                                 // Design sketch; T07.3.2
    public void Reload(int layerIndex, string json);                                     // R1 (stream or string)
    /// <summary>Re-reads documents a watcher flagged; a flag check when nothing is pending.</summary>
    public void ApplyPendingChanges();                                                   // Design sketch, Threading; T07.6.1

    // One-off reads (R2); semantics in section 2. GetBoolean/GetString (R2, R8) wait for Phase 18.
    public float  GetSingle(string path);          public bool TryGetSingle(string path, out float value);           // R2; sketch
    public double GetDouble(string path);          public bool TryGetDouble(string path, out double value);          // R2
    public int    GetInt32(string path);           public bool TryGetInt32(string path, out int value);              // R2
    public RawTokenValue GetRaw(string path);      public bool TryGetRaw(string path, out RawTokenValue value);      // R2 ("raw lookup"); Decided (D-04)
    public bool TryGetInfo(string path, [NotNullWhen(true)] out TokenInfo? info);                                     // T02.8.4 (metadata by path); needs owner approval

    // Handles (R3); creation throws for a missing path (design)
    public SingleTokenHandle Single(string path);                                        // R3; design sketch
    public DoubleTokenHandle Double(string path);                                        // R3
    public Int32TokenHandle  Int32(string path);                                         // R3
    public RawTokenHandle    Raw(string path);                                           // T07.1.1 (raw handle); Decided (D-04)

    // The same reads and handles by TokenPath (OM 3: they pass Text to the same lookup)
    public float  GetSingle(TokenPath path);       public bool TryGetSingle(TokenPath path, out float value);
    public double GetDouble(TokenPath path);       public bool TryGetDouble(TokenPath path, out double value);
    public int    GetInt32(TokenPath path);        public bool TryGetInt32(TokenPath path, out int value);
    public RawTokenValue GetRaw(TokenPath path);   public bool TryGetRaw(TokenPath path, out RawTokenValue value);
    public bool TryGetInfo(TokenPath path, [NotNullWhen(true)] out TokenInfo? info);
    public SingleTokenHandle Single(TokenPath path);   public DoubleTokenHandle Double(TokenPath path);
    public Int32TokenHandle  Int32(TokenPath path);    public RawTokenHandle    Raw(TokenPath path);

    // Listing (AnimationEditor "list tokens for a picker")
    public IReadOnlyList<TokenInfo> GetTokens();                                         // T02.8.4 (document order; A24 inside extending groups)
    public IReadOnlyList<TokenInfo> GetTokens(string type);                              // T02.8.4 ("filterable by type")

    // Errors and events (R5; design "Errors never throw")
    public IReadOnlyList<TokenError> Errors { get; }                                     // Design sketch; T02.9.2 (warnings included)
    public event Action<TokenSetChangedEventArgs>? Changed;                              // R5; design sketch (e => Log(e.Changes))
    public event Action<TokenErrorsChangedEventArgs>? ErrorsChanged;                     // Design "an Errors event"; name needs owner approval

    // Multi-document structural edits (Phase 03 Decisions)
    public TokenEditResult Rename(string path, string newName);                          // Design "Renaming ... rewrites every alias"; T03.7.2
    public TokenEditResult Move(string path, string newParentPath);                      // T03.7.2
}
```

A property and an event cannot share the name `Errors`, so the design doc's "`Errors` event and list" becomes `Errors` plus `ErrorsChanged`.

**Layer membership** (needs owner approval). A document may be re-added to the same set at any time: `SetLayers([base, hard])` after `SetLayers([base])` reuses `base` (T07.4.1), and toggling `Hard` off and on works (R7). Within one stack a document appears at most once, since a rename would otherwise rewrite it twice; across sets, a document belongs to at most one set at a time, because Phase 03 alias rewriting and Phase 07 edit notifications need one owner. Removing it frees it.

**Layer merge** (Decided (Q14, Q25)). A later layer replaces the whole token at a path and may change its `$type`; group `$type`, `$description` and `$deprecated` are later-wins per property; `$extends` applies after the merge (OM 6).

**`Reload` semantics** (Decided by recommendation (F01.3)). `Layers[i]` keeps the same `TokenDocument` instance; its content becomes a new immutable version (`Version` increments, `IsDirty` clears) and its `Options` and `SourcePath` are kept. A stream with `CanRead == false` is a programmer error and throws `ArgumentException`, like a null argument; a stream that throws `IOException` while being read is not (section 3).

### 1.4 Handles

```csharp
/// <summary>A cached reference to one path; updates in place and keeps its last good value on error.</summary>
public abstract class TokenHandle<T>                                                      // R3; design core types
{
    private protected TokenHandle();                                                     // only AmberIndex derives
    public string Path { get; }                                                          // R3 ("a cached reference to one path")
    /// <summary>Value, error and generation read from one snapshot, so they always agree.</summary>
    public abstract TokenHandleState<T> State { get; }                                   // T07.1.2; needs owner approval
    /// <summary>The current value, or the last good one while the token is in error. Same as State.Value.</summary>
    public T Value { get; }                                                              // R3; T07.1.2 (no lock, no allocation)
    public event Action<T, T>? Changed;                                                  // R3, R5; design sketch (old, now)
}
public readonly struct TokenHandleState<T>                                               // needs owner approval
{
    public T Value { get; }
    [MemberNotNullWhen(true, nameof(Error))] public bool IsInError { get; }
    public TokenError? Error { get; }                                                    // the same entry Errors holds
    public int Generation { get; }                                                       // OM 6 snapshot generation
}
public sealed class SingleTokenHandle : TokenHandle<float>  { public override TokenHandleState<float>  State { get; } }
public sealed class DoubleTokenHandle : TokenHandle<double> { public override TokenHandleState<double> State { get; } }
public sealed class Int32TokenHandle  : TokenHandle<int>    { public override TokenHandleState<int>    State { get; } }
public sealed class RawTokenHandle    : TokenHandle<RawTokenValue> { public override TokenHandleState<RawTokenValue> State { get; } }
```

**Why an abstract base.** Under Mono AOT and Unity IL2CPP, "no boxing" rules out `(T)(object)x`, and Unity 2021.3 IL2CPP throws `ExecutionEngineException` for a generic virtual method instantiated over a value type (netstandard2-unity research). `State` is an ordinary abstract property on a generic class, not a generic virtual method, so IL2CPP generates each closed type at build time. CLAUDE.md's "`sealed` by default unless inheritance is explicitly required" covers it: the design doc requires `TokenHandle<T>`, and per-type code without boxing requires subclasses. `TokenSet.Single` returns the sealed type, so the call devirtualizes. The `private protected` constructor keeps the hierarchy closed; no public generic method dispatches virtually over `T`, and there is no `Get<T>()`. Subclass names need owner approval.

**One read, one state.** The snapshot holds a handle-state table (OM 6): per-type arrays, one entry per live handle, with the converted value (last good carried forward), the error and the generation. `State` is one `Volatile.Read` plus one array read, so value and error never disagree; `Value` is `State.Value`. A conversion that fails on reload (an `Int32` handle when the value becomes `1.5`) or a `$type` change keeps the last good value, and `Errors` holds a `ConversionFailed` or `TypeMismatch` error at that path, which `State.Error` returns and `ErrorsChanged` reports (design: handles keep the last good value and the Errors list and event report it; needs owner approval). Queries agree: `GetInt32` there throws `FormatException`, `TryGetInt32` returns false. Decided by recommendation (F01.3), from Phase 07's open questions: one shared handle per path and type; a removed path keeps its last good value plus an error until it returns.

### 1.5 Values, changes and the listing

```csharp
public enum TokenValueKind { Raw, Number }                                                // OM 4; Phase 10 and 18 append members

/// <summary>The exact UTF-8 source text of a token's value; no System.Text.Json type.</summary>
public readonly struct RawTokenValue : IEquatable<RawTokenValue>                         // Decided (D-04); T06.3.1 names it
{
    public ReadOnlyMemory<byte> Utf8 { get; }                                            // no allocation; over the immutable source (OM 2)
    public RawValueKind Kind { get; }                                                    // own enum, from the first significant byte
    public string? Type { get; }                                                         // the effective $type as written; null outside a token's $value
    public string GetRawText();                                                          // allocates
    public override string ToString();                                                   // same as GetRawText()
    // Byte equality of Utf8 plus ordinal Type; two defaults are equal. Not whitespace-insensitive
    // (Phase 07, T07.2.3, compares that way separately). Decided by recommendation (QA review)
    public bool Equals(RawTokenValue other);
    public override bool Equals(object? obj);
    public override int GetHashCode();                                                   // content-based, consistent with Equals
    public static bool operator ==(RawTokenValue left, RawTokenValue right);
    public static bool operator !=(RawTokenValue left, RawTokenValue right);
}
public enum RawValueKind { Object, Array, String, Number, True, False, Null }             // Decided (D-04)

/// <summary>One resolved value as an event carries it.</summary>
public readonly struct TokenValue                                                        // R5 ("old and new value"); needs owner approval
{
    public TokenValueKind Kind { get; }
    public string? Type { get; }
    public double Number { get; }                                                        // valid when Kind == Number
    public RawTokenValue Raw { get; }                                                    // always set (OM 4)
}

public enum TokenChangeKind { Added, Removed, Updated }                                   // T07.2.1 (added and removed paths)
public readonly struct TokenChange                                                       // R5
{
    public string Path { get; }
    public TokenChangeKind Kind { get; }
    public TokenValue? OldValue { get; }                                                 // null when Added
    public TokenValue? NewValue { get; }                                                 // null when Removed
}

public sealed class TokenSetChangedEventArgs                                              // R5; design sketch e.Changes
{
    public IReadOnlyList<TokenChange> Changes { get; }                                   // every changed path, document order
    public int Generation { get; }                                                       // snapshot generation (OM 6), for ordering
}
public sealed class TokenErrorsChangedEventArgs                                           // Design "Errors event"
{
    public IReadOnlyList<TokenError> Errors { get; }                                     // the whole current list
    public int Generation { get; }
}

/// <summary>One token for a picker, from one snapshot.</summary>
public sealed class TokenInfo                                                             // T02.8.4; type name needs owner approval
{
    public string Path { get; }
    public string? Type { get; }                                                         // null when in error with no type
    public TokenValueKind Kind { get; }
    public string? Description { get; }                                                  // spec 5.2.1
    public bool IsDeprecated { get; }                                                    // spec 5.2.4, 6.3 cascade applied
    public string? DeprecationReason { get; }
    public RawTokenValue? Extensions { get; }                                            // Design "$extensions read and exposed"; null when absent
    public int LayerIndex { get; }                                                       // T02.8.4 ("defining layer")
    public bool IsInError { get; }                                                       // T02.8.4 ("error state")
}
```

The event args derive from nothing (`System.EventArgs` adds no member) and the events use `Action<...>` because the design sketch subscribes with one-argument and two-argument lambdas. `ErrorsChanged` fires when only warnings change (Decided by recommendation (F01.3), the Severity draft's sub-question).

**`System.Text.Json` interop is the consumer's** (Decided (D-04)). The core exposes no `JsonElement`: a returned element would put `System.Text.Json` in the public surface, and one that is not cloned points into pooled memory. A consumer who wants one writes `using var d = JsonDocument.Parse(raw.Utf8, new JsonDocumentOptions { CommentHandling = JsonCommentHandling.Skip, AllowTrailingCommas = true }); var e = d.RootElement.Clone();` (the options matter because lenient raw text may hold comments or trailing commas, OM 4). A separate `AmberIndex.SystemTextJson` package with that helper needs owner approval.

### 1.6 `TokenError`, `TokenErrorKind`, `TokenErrorSeverity`

```csharp
public sealed class TokenError : IEquatable<TokenError>                                  // Design core types; OM 5
{
    public TokenErrorKind Kind { get; }                                                  // Design
    public string? Path { get; }                                                         // Design; null for document-level errors
    public string Message { get; }                                                       // Design
    public TokenErrorSeverity Severity { get; }                                          // Decided (Severity)
    public TokenDocument? Document { get; }                                              // T01.2.4
    public int? LayerIndex { get; }                                                      // T01.2.4
    public int Line { get; }                                                             // T01.2.4; Decided (Q27): 1-based
    public int Column { get; }                                                           // 1-based, UTF-16 code units; 0 when no position
    public bool Equals(TokenError? other);  public override bool Equals(object? obj);  public override int GetHashCode();
    public override string ToString();                                                   // kind name from a switch, never Enum.ToString (OM 5)
}
public enum TokenErrorSeverity { Error, Warning }                                         // Decided (Severity)
public enum TokenErrorKind { MalformedJson, MissingRootValue, InvalidUtf8, UnsupportedEncoding, /* ...the OM 5 list... */ ReadFailed, ConversionFailed }
```

The kinds are exactly OM 5's list, in that order, members only ever appended; each kind has a fixed class (Decided (Severity)): **Error** in both modes, **Violation** (a Warning in lenient mode, an Error under `Strict`), **Advisory** (always a Warning) or **StrictOnly** (not reported in lenient mode, an Error under `Strict`). StrictOnly: `StrictJsonViolation` (comments, trailing commas; D-03 accepts them and the spec's examples contain them). Violations: `DuplicateKey`, `InvalidMember`, `UnknownProperty` (a root `$schema` is accepted silently in both modes, A09) and `UnknownType` (A29). Advisories: `CaseOnlyNameCollision`, `EmptyName`, `IncompleteToken`. `PointerTargetNotToken` and `RefAndValue` follow Decided (Q24).

### 1.7 `TokenPath`

As OM 3: `public readonly struct TokenPath : IEquatable<TokenPath>` with `Text`, `Segments` (a struct enumerator of `ReadOnlySpan<char>`), `GetSegments()` returning `IReadOnlyList<string>` (allocates; for code that cannot use spans), `TryParse(string, out TokenPath)`, `TryParseAlias(string, out TokenPath)`, ordinal `Equals`, `GetHashCode` (through `StringComparer.Ordinal`), `ToString()` returning `Text`, and `==`/`!=`. Internally a dictionary keyed by `TokenPath` always passes an explicit internal ordinal comparer, never `EqualityComparer<TokenPath>.Default`, which IL2CPP may not generate for a value type. Source: R2, T01.2.2.

### 1.8 `TokenEditResult`

```csharp
public readonly struct TokenEditResult                                                   // T03.3.2; Decided by recommendation (F01.3) for T03.3.3
{
    [MemberNotNullWhen(false, nameof(Error))] public bool Applied { get; }
    public TokenError? Error { get; }                                                    // the reason when refused
    /// <summary>Every resolved path whose value the edit changed, extending groups included.</summary>
    public IReadOnlyList<string> ChangedPaths { get; }                                   // Decided (Q28); empty when refused
}
```

A result type, not `bool TrySetValue(..., out TokenError)`, because structural and multi-document edits need the same shape and Q28 needs the changed paths.

### 1.9 `TokenFileWatcher`

```csharp
[UnsupportedOSPlatform("browser")]
[UnsupportedOSPlatform("ios")]
[UnsupportedOSPlatform("tvos")]
public sealed class TokenFileWatcher : IDisposable                                       // Design core types; T07.6.2
{
    /// <summary>Watches the directory for files that are layers of the set (matched by SourcePath).</summary>
    public TokenFileWatcher(TokenSet tokens, string directory);                          // Design sketch
    public void Dispose();
}
```

- **Platforms.** `System.IO.FileSystem.Watcher` builds a "platform not supported" implementation for `ios` and `tvos`, and the browser has no file system. The current `dotnet/runtime` reference source carries no `[UnsupportedOSPlatform]` on `FileSystemWatcher` itself, so CA1416 may not catch it; AmberIndex marks all three so consumers are warned. The scaffold build confirms the set against the `net10.0` reference assembly (T01.9.3). On a runtime where `FileSystemWatcher` throws `PlatformNotSupportedException`, so does the constructor (Decided by recommendation (F01.3), T07.6.4: "throws clearly").
- **No I/O in the core** (needs owner approval). For each layer it maps, the watcher registers an internal per-document pending source with the set: a `Func<Stream>` that opens the file, plus a flag. Flags are keyed by `TokenDocument`, not by layer index, because `RemoveLayer` and `MoveLayer` shift indices. `ApplyPendingChanges()` only invokes the delegates of flagged documents still in the stack; every `File` call lives in `TokenFileWatcher`.
- **Never silently idle** (T07.6.4; seamless-consumer directive; needs owner approval). The constructor throws `InvalidOperationException` if no layer's `SourcePath` lies inside `directory`, the "typos fail at startup" rule. A layer gets a `SourcePath` from `LoadFile` or `TokenLoadOptions.SourcePath`. Both `directory` and each `SourcePath` are normalized with `Path.GetFullPath` (relative paths resolve against the current directory at that moment) and compared ordinal-ignore-case on Windows and macOS, ordinal elsewhere. Layers added later with a matching `SourcePath` are picked up.

## 2. Accessor semantics (T01.3.2)

Decided by recommendation (F01.3): `Get*` throws, `TryGet*` returns false, nothing truncates, and `GetSingle` precision loss is silent and documented. Exception types follow `JsonElement`, the model the accessor names already copy (project_decisions, Architecture): a missing path is `KeyNotFoundException` (as `JsonElement.GetProperty`), a value of the wrong kind is `InvalidOperationException` (as `JsonElement.GetDouble` on a non-number), and a number the target type cannot represent is `FormatException` (as `JsonElement.GetInt32`). A null path is a programmer error: `ArgumentNullException` from `Get*`, `TryGet*` and handle creation alike. A token in error reads its last good value, so queries and handles agree (OM 6). Rejected: `InvalidOperationException` for every non-missing case.

| Accessor | Case | `Get*` | `TryGet*` |
|---|---|---|---|
| Single, Double, Int32 | `number`, in range | value | true, value |
| any | null path | `ArgumentNullException` | `ArgumentNullException` |
| any | missing path; empty or malformed path text (never a key) | `KeyNotFoundException` | false |
| any | a group path (`color`) | `KeyNotFoundException`, message says it is a group | false |
| any | `color.accent` when only `color.accent.$root` exists | `KeyNotFoundException`: the path names the group; read `color.accent.$root` (A15, spec 6.2 Example 10) | false |
| any | path deleted by a reload | `KeyNotFoundException` (absent from the snapshot) | false |
| any | path with duplicate members | the last occurrence's value (Decided (D-07)) | true |
| Single, Double, Int32 | wrong type (`color`, any official raw type) | `InvalidOperationException` naming the `$type` | false |
| Single, Double, Int32 | raw non-standard or vendor type (`boolean`, `vendor.thing`) | `InvalidOperationException` | false |
| Int32 | non-integral (`1.5`) or outside `int` (`1e12`) | `FormatException`; never truncates | false |
| Int32 | `-0`, `3.0`, `1e2` | `0`, `3`, `100` | true |
| Single | precision loss (`0.1`, `16777217`) | nearest `float` (`16777216f`), silent, documented | true |
| Single | finite but beyond `float` range (`1e39`) | `FormatException` (Decided (D-08)) | false |
| Double | any finite `number` | value (`-0` keeps its sign, A30) | true |
| any | token in error with a last good value | last good value | true, last good value |
| any | token in error, never resolved (first load) | `InvalidOperationException` naming the error | false |
| any | deprecated token | value; `$deprecated` is exposed, never interpreted | true |
| Raw | any type, `number` included | `RawTokenValue` (the lexeme for numbers) | true |
| Raw | alias or whole-value `$ref` token | the end of the chain's raw value (Decided (D-04), Q24) | true |
| Raw | composite with inner aliases | source text, inner aliases unresolved until Phase 10 (A19) | true |

| Handle case | Behavior |
|---|---|
| Creation: missing path, group path, path deleted by a reload | `KeyNotFoundException` (design: "throws if the path doesn't exist") |
| Creation: wrong type (`Single` on a `color`) | `InvalidOperationException` (T07.1.1) |
| Creation: `Int32` on `1.5`, `Single` on `1e39` | `FormatException`, as `GetInt32`/`GetSingle` |
| Creation: token in error with no last good value | `InvalidOperationException`, as `Get*`, so a per-frame read never throws (needs owner approval) |
| Creation: token in error with a last good value | handle created; `State.IsInError` true |
| `Value`, `State` afterwards | never throw: current or last good value (R3, design) |
| Value stops converting on reload (`1.5`, `1e39`) | last good value; `ConversionFailed` in `State.Error` and in `Errors` |
| `$type` changes on reload (`number` to `color`, allowed by Q14) | last good value; `TypeMismatch` in `State.Error` and `Errors` until it is a `number` again |
| Path removed by a reload | last good value; error until the path returns |

## 3. Exception contract (T01.3.3)

Content problems are `TokenError`s; exceptions are programmer or environment errors (CLAUDE.md, Coding Conventions). Nothing below throws during load, reload or apply because of what a file contains (design: "Errors never throw during a reload"; A28 reads the spec's "throw" as "report").

| Throws | Exception |
|---|---|
| Any null argument, `TryGet*` included; also `TokenPath.TryParse` and `TokenPath.TryParseAlias`, deliberately unlike the BCL's `TryParse`, which returns `false` for null | `ArgumentNullException` |
| `Get*` or handle creation: missing or group path | `KeyNotFoundException` |
| `Get*` or handle creation: wrong type, or in error with no last good value | `InvalidOperationException` |
| `GetInt32`, `GetSingle` or handle creation on an unrepresentable number | `FormatException` |
| `layerIndex` out of range (`Reload`, `RemoveLayer`, `MoveLayer`) | `ArgumentOutOfRangeException` |
| A document twice in one stack, or already in another set | `ArgumentException` / `InvalidOperationException` (needs owner approval) |
| `Load(Stream)` or `Reload` on a stream with `CanRead == false`; `Save` on one with `CanWrite == false` | `ArgumentException` |
| `Load(Stream)`, `LoadFile` or `Save(Stream)` when the stream or file throws | that exception, unchanged |
| Watcher constructor: missing directory; no layer maps to it; unsupported runtime | `DirectoryNotFoundException`; `InvalidOperationException`; `PlatformNotSupportedException` |
| An exception thrown by a consumer's event handler | propagates unchanged; the snapshot is already published (Decided by recommendation (F01.3)) |

| Never throws | Content problems become |
|---|---|
| `Load` (every overload), for any bytes or string | `TokenDocument.Errors` |
| `AddLayer`, `SetLayers`, `RemoveLayer`, `MoveLayer` | `TokenSet.Errors`, `ErrorsChanged` |
| `Reload`: bad JSON, deleted token, cycle, a stream that throws `IOException` | `Errors`; handles keep last good values; `ReadFailed` for the I/O case |
| `ApplyPendingChanges()`: locked or half-written file | `ReadFailed`; the document stays flagged and retries (T07.6.3) |
| `Errors`, `GetTokens`, `TryGet*` (non-null path), `handle.Value`, `handle.State` | n/a |
| A refused edit: unknown, empty or malformed path; a duplicated path (Decided (D-07)); wrong shape; cycle; dangling alias; a document that failed to parse; `SetValue(NaN or infinity)` (D-08, T03.2.3) | `TokenEditResult.Error`; bytes, model and `Version` unchanged (T03.3.1) |
| `Save` of a document that failed to parse | writes the original bytes (OM 2) |

Decided by recommendation (F01.3): the dangling-alias check for `SetAlias`, `Delete` and `Rename` covers the whole set the document belongs to, evaluated at apply time (the design's "in other loaded layers"); a standalone document checks itself. `TokenSet` is not `IDisposable`: it holds no resource, so T01.3.3's "edits on a disposed set" has no case, and `TokenFileWatcher.Dispose` is idempotent with no other members to misuse.

## 4. Threading contract (T01.3.4)

Matches the design doc's *Threading* paragraph and OM 6 (immutable snapshot, one `Volatile.Write` publish, a writer lock, lock-free readers). Reviewed by `platform-compat` during the F01.3 review.

- **No threads or timers in the core.** `Reload`, `ApplyPendingChanges`, layer changes, edits and every event run synchronously on the caller's thread; nothing in `TokenSet` starts a thread, timer or task, because the Unity Web platform has no managed threads. Only the opt-in `TokenFileWatcher` uses `FileSystemWatcher`'s thread, and nothing in `TokenSet` requires it.
- **Reads are lock-free and safe from any thread**, concurrently with each other and with writers: `Get*`, `TryGet*`, `TryGetInfo`, `handle.Value`, `handle.State`, `Errors`, `GetTokens`, `Layers`. Each does one `Volatile.Read` of the current snapshot and sees it whole. Two separate calls may straddle a swap; `handle.State` gives value and error from one read, and a consumer needing several values from one state reads them on the thread that applies changes.
- **Writers are serialized** by one writer lock per set: `AddLayer`, `RemoveLayer`, `SetLayers`, `MoveLayer`, `Reload`, `ApplyPendingChanges`, `Rename`, `Move`, handle creation, and edits on a document in a set. They are safe from any thread, and two concurrent `Reload`s both land (T07.7.1), but the intended use is one thread. A standalone document serializes its own edits.
- **Events fire synchronously on the writing thread**, after the snapshot is published and the lock released, so a handler may read values or call `Reload` without deadlock (T07.3.3). Because the lock is released first, writes from two threads can deliver events out of order; each event carries the snapshot `Generation`, so a listener can drop stale ones. Order within one write: the set-wide `Changed` first, then per-handle `Changed`, as T07.3.1 states (Decided by recommendation (F01.3); Phase 07's open question suggested the reverse, and the task text wins).
- **The watcher's thread only flags.** It sets a per-document pending flag (`Volatile`/`Interlocked`) and touches nothing else: no file read, no resolve, no event, no writer lock. With nothing pending, `ApplyPendingChanges()` is one `Volatile.Read` and allocates nothing (Phase 07 Done when).
- **`TokenDocument` reads** (`Save`, `ToUtf8Bytes`, `ToString`, `Errors`, `Version`, `GetExtraMembers`) read one immutable version and are safe from any thread. A `RawTokenValue` stays valid after later edits and reloads (OM 2).
- Event `add`/`remove` are thread-safe (compiler-generated field-like events).

## 5. Pinning the public API (T01.3.5)

Decided by recommendation (F01.3): **`Microsoft.CodeAnalysis.PublicApiAnalyzers`**, referenced with `PrivateAssets="all"` through `Directory.Packages.props`: a build-time analyzer with no runtime dependency, so the package's dependency list stays empty (T01.9.3). **One** pair, `src/AmberIndex/PublicAPI.Shipped.txt` and `PublicAPI.Unshipped.txt`, shared by both targets, each starting with `#nullable enable` so nullable annotations are pinned too; there are no per-target files, because a member present on only one target is a decision, not an accident (project_rules, Writing Code), and the shared pair makes any such difference fail the build. With warnings as errors, an unlisted new member (RS0016) or a removed listed one (RS0017) fails the build. Every overload is listed, the `TokenPath` ones included. The rules against several overloads with optional parameters (RS0026, RS0027) are why section 1 uses explicit overloads.

Rejected for now: SDK package validation (`EnablePackageValidation` with `PackageValidationBaselineVersion`) needs a shipped baseline, so it helps only from the second release; a snapshot test of the API text (PublicApiGenerator plus Verify) adds test dependencies and reports drift later than the build. **Phase 16 inherits** the analyzer and adds package validation once a first package exists. New obligation for Phase 16: moving `Unshipped` lines into `Shipped` is a release step and gets a line in the `/release` skill.

## 6. Platform rules for the API

- **Same surface on `netstandard2.0` and `net10.0`.** Nothing public needs a polyfill to compile unless the polyfill is internal: compiler attributes are internal `#if !NET` copies in their real namespaces (nullable attributes including `NotNullWhen` and `MemberNotNullWhen`, `UnsupportedOSPlatformAttribute`), missing members are internal extension blocks, and string hashing uses `StringComparer.Ordinal` (T01.4.4; netstandard2-unity research).
- **No `init` and no `required`** anywhere public: Unity's C# 9 compiler lists init-only setters as unsupported. `IsExternalInit` is polyfilled internally only if internal code uses records or `init`. No default interface members, no covariant returns.
- **No `System.Text.Json` type in the public surface** at all (section 1.5).
- **Numbers are internal and identical on every target** (Decided (D-08)). Parsing and formatting are AmberIndex's own (OM 4), never `Utf8JsonReader.GetDouble`/`TryGetDouble`/`GetSingle`, `JsonElement.GetDouble`, `Utf8JsonWriter.WriteNumberValue(double)`, `double.Parse` or `double.ToString` (on `netstandard2.0` these use an approximate parser and `G17` output). The T01.7.3 banned-API list carries those members.
- **Input is a `Stream`, a string or UTF-8 bytes** (R1); `LoadFile` is an addition, never the only way. `ReadOnlySpan<byte>` and `ReadOnlyMemory<byte>` come from `System.Memory`, which the `System.Text.Json` package brings (Unity 2021.2+ supplies it in-box). Every span member has a non-span equivalent (`Load(string)`, `Load(Stream)`, `GetRawText()`, `GetSegments()`), because span parameters under IL2CPP have an unverified forum report against them.
- **No generic virtual or generic interface methods over value types** reachable from the API (section 1.4); no `EqualityComparer<T>.Default` over library structs internally (section 1.7); no `Enum.ToString`/`Enum.GetValues` in messages (OM 5).
- **Explicit overloads, not optional parameters**, so new options never break binary compatibility.

## 7. Beyond the design doc / needs owner approval

Each item applies as written (the default) unless the owner says otherwise.

Accepted by default 2026-11-30 (owner bulk-accepted the recorded recommendation; not a deliberate owner decision; revisit freely): every row below as its default column says.

| Item | Default if no answer |
|---|---|
| `TokenError`'s `Document`, `LayerIndex`, `Line`, `Column` beyond the design doc's path, kind and message | kept |
| Named support types: `RawValueKind`, `TokenValueKind`, `TokenValue`, `TokenChange`, `TokenChangeKind`, `TokenInfo`, `TokenMember`, `TokenMemberKind`, `TokenEditResult`, `TokenFormatting`, `TokenLoadOptions`, `TokenHandleState<T>` | kept with these names |
| Handle subclass names (`SingleTokenHandle` and so on) and `State` | kept |
| Handle creation throws for a token in error with no last good value | throws (`InvalidOperationException`) |
| `ConversionFailed` and `TypeMismatch` entering `Errors` for a live handle | listed |
| `ErrorsChanged` as the event's name; `Generation` on event args | kept |
| `TryGetInfo`, `TokenDocument.Options`, `GetExtraMembers` | kept |
| `IsDirty`, `TokenDocument.Changed`, the `AddToken` position overload | kept |
| `LoadFile`, `SourcePath` (document and options) | kept |
| Watcher: constructor throws when nothing maps; `GetFullPath` with OS-dependent case; `browser`, `ios`, `tvos` marks; internal per-document pending source | as section 1.9 |
| `SetType`, `SetDeprecated` (F03.8) | kept, built in Phase 03 |
| `SetValue(long)`, `Reload(int, string)` | kept |
| `MaxDepth` default 64 | 64 until Phase 13 sets limits |
| Layer membership (re-add allowed; once per stack; one set at a time) | as section 1.3 |
| `ReadFailed` kind | kept |
| A separate `AmberIndex.SystemTextJson` package | not built |

## 8. Open questions

None for the owner. Points the owner left to this appendix, **Decided by recommendation (F01.3)**: the throw-versus-false split and the `JsonElement` exception types (section 2); the result type for edits (T03.3.3, section 1.8); `Reload` keeps the document instance (1.3); one shared handle per path and type, and a removed path's handle keeps its last good value with an error (1.4); set-wide event before handle events, per T07.3.1 (4); `ErrorsChanged` fires for warning-only changes (1.5); event-handler exceptions propagate (3); the dangling-alias check covers the whole set at apply time (3); `TokenSet` is not `IDisposable` (3); the watcher constructor throws `PlatformNotSupportedException` where `FileSystemWatcher` cannot work (1.9); PublicApiAnalyzers with one shared file pair (5); no `LoadAsync` in v1 (a consumer can copy a browser stream to a string first); `SetValue(-0.0)` writes `0`, as the D-08 draft lays out.

Still to verify, not to decide: the watcher's `[UnsupportedOSPlatform]` set against the `net10.0` reference assembly on the scaffold build (T01.9.3).
