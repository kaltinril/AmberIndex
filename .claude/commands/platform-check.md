# /platform-check: Audit code for platform-reach assumptions

Scans `src/` for assumptions that would break on `netstandard2.0` (including Unity on Mono and IL2CPP), under Native AOT or trimming, in the browser, or on mobile, and reports findings with suggested fixes. Delegate deeper analysis to the `platform-compat` agent.

## Steps

1. **Reflection and serialization (AOT / trimming):**
```
Search for: JsonSerializer., JsonSerializerContext, JsonSerializable
Search for: System.Reflection, GetType(, Type.GetType, Activator.CreateInstance, dynamic
Search for: System.Reflection.Emit, DynamicMethod, Expression.Compile, MakeGenericType (break under Unity IL2CPP as well as Native AOT)
Search for: [RequiresUnreferencedCode] / [RequiresDynamicCode] on public APIs
```

2. **File system outside the watcher (browser, TitleContainer):**
```
Search for: File., Directory., FileStream, Path.GetFullPath, FileSystemWatcher
Flag: any of these outside TokenFileWatcher
Verify: TokenFileWatcher carries [UnsupportedOSPlatform] for "browser", "ios" and "tvos"
Verify: nothing outside TokenFileWatcher depends on it (FileSystemWatcher is missing or unreliable on some Unity players)
Verify: every public load path accepts a Stream or a string
```

3. **Target-specific APIs (netstandard2.0 vs net10.0):**
```
Search for: #if NET / #if NETSTANDARD blocks; check both branches do the same thing
Search for: span-based overloads, HashCode, Index/Range ([^1], [..]), string.Contains(char), newer JsonElement members
```

4. **Culture and formatting:**
```
Search for: double.Parse, float.Parse, ToString( without CultureInfo.InvariantCulture
Search for: Environment.NewLine in writer code (line endings must come from the file)
```

5. **Threading:**
```
Search for: Task.Run, ThreadPool, SynchronizationContext, async void
Verify: events are raised on the thread calling ApplyPendingChanges() or Reload(...)
```

6. **Dependencies:**
```
Check: the core csproj targets netstandard2.0;net10.0 and references nothing beyond System.Text.Json (netstandard2.0 only)
```

## Report format

For each finding:
- File and line number
- The problematic code snippet
- Severity: `BREAK` (fails or behaves differently on some target) or `WARN` (fragile)
- Suggested fix

End with a summary count: `N BREAK, M WARN issues found.`
