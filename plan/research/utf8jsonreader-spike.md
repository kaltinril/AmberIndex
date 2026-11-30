# Utf8JsonReader span spike (input for D-02)

Run by the Phase 02 session on 2026-11-29 and re-verified by that session. The spike code was a throwaway in a session scratchpad and is not committed; this note keeps the findings.

## Verdict

A single `Utf8JsonReader` pass with `CommentHandling.Allow` and `AllowTrailingCommas = true`, keeping the gaps between tokens as trivia, reconstructs every loadable input byte for byte.

Hosts, all with identical output:

- `net8.0` (in-box System.Text.Json 8.0.34)
- `net10.0` (in-box 10.0.15)
- `net48` with the System.Text.Json 11.0.0 package on its default asset (`lib/net462`)
- `net48` forced onto the package's `netstandard2.0` asset

Inputs covered: comments in every position, trailing commas, CRLF, LF, CR and mixed line endings, tabs, number lexemes (`1.50`, `1e3`, `-0`, `1E-7`, huge numbers), escapes, non-ASCII text, empty containers and nesting.

## Offset rules

- A token starts at `TokenStartIndex`: the opening quote for strings and property names, the first `/` for comments.
- A token's end is computed from `ValueSpan`: add 2 for the quotes on strings and names, 2 for `//`, and 4 for `/* */`.
- Never use `BytesConsumed` for spans. It includes the colon after a property name and the line ending after a `//` comment.
- Gaps between tokens contain only whitespace, commas and colons. A trailing comma sits in the gap before the closing bracket.

## Wrapper the library must add (same on every target)

1. **BOM:** the reader rejects a UTF-8 BOM. Strip it, keep it as a prefix, and offset every position by 3.
2. **UTF-8 validation:** `Read()` does not validate UTF-8 inside strings, names or comments. The library must validate them itself to report a malformed-JSON `TokenError` with a position.
3. **Missing root value:** a file that contains only a comment raises no error. Check that a root value exists.
4. **Error positions:** `JsonException.LineNumber` and `BytePositionInLine` are filled on every host. Both are 0-based and counted in bytes, not characters, and they are exact for bad values. `Path` is null.
5. **Limits:** `MaxDepth` defaults to 64 and can be configured (relevant to Phase 13).
6. **Duplicate keys:** they reach the caller untouched, so D-07 is entirely the library's decision.

## Reader limitations (same on every target)

These inputs cannot be loaded and would be malformed-JSON errors, even though D-03 accepts comments:

- a comment between a property name and its colon, for example `{"a" /*c*/ : 1}`
- a `//` comment that contains U+2028 or U+2029

Both are rare. The D-02 decision should state them for the owner.

## Plan correction: the net48 test host

On `net48`, NuGet resolves System.Text.Json's `lib/net462` build, not its `netstandard2.0` build. The `net48` test host (T01.4.3) therefore exercises AmberIndex's own `netstandard2.0` asset, but not the System.Text.Json DLL that Unity loads. The `net48` host covers the System.Text.Json build Unity ships only if the test project forces the package's `netstandard2.0` asset. In this spike the two builds gave identical results.
