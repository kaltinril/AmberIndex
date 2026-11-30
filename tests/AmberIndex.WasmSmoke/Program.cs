using System;
using AmberIndex;

// TODO(T02.11.2): load a token file from a string (the browser has no file system), resolve a value and
// print it, once the reader exists; until then it only proves the core publishes trimmed for browser-wasm
// with no trim or AOT warnings. Never reference TokenFileWatcher here: it is unsupported in the browser.
var packageId = AmberIndexInfo.PackageId;
if (packageId != "AmberIndex")
{
    Console.Error.WriteLine($"browser-wasm smoke FAILED: expected package ID 'AmberIndex' but was '{packageId}'.");
    return 1;
}

Console.WriteLine("browser-wasm smoke OK");
return 0;
