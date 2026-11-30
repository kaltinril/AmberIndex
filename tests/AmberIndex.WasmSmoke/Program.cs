using System;
using AmberIndex;

// T02.11.2: the browser has no file system, so the smoke loads token text from a string. It proves the core
// publishes trimmed for browser-wasm with no trim or AOT warnings and that loading works there. Extend it to
// resolve a value once the resolver exists. Never reference TokenFileWatcher here: it is unsupported in the browser.
var valid = TokenDocument.Load("{\"Enemy\": {\"Speed\": {\"$value\": 120, \"$type\": \"number\"}}}");
if (valid.Errors.Count != 0)
{
    Console.Error.WriteLine("browser-wasm smoke FAILED: the valid document reported errors.");
    return 1;
}

var truncated = TokenDocument.Load("{\"Enemy\": ");
if (truncated.Errors.Count != 1 || truncated.Errors[0].Kind != TokenErrorKind.MalformedJson)
{
    Console.Error.WriteLine("browser-wasm smoke FAILED: the truncated document did not report exactly one MalformedJson error.");
    return 1;
}

Console.WriteLine("browser-wasm smoke OK");
return 0;
