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

// T03.11.2: the edit and save paths are published trimmed too.
var edited = TokenDocument.Load("{\"Enemy\": {\"$type\": \"number\", \"Speed\": {\"$value\": 120}, \"Old\": {\"$value\": 1}}}");
if (!edited.SetValue("Enemy.Speed", 140).Applied
    || !edited.Delete("Enemy.Old").Applied
    || !edited.AddToken("Enemy.Range", null, "300", null).Applied
    || !edited.SetAlias("Enemy.Range", "Enemy.Speed").Applied
    || !edited.SetRawValue("Enemy.Speed", "150").Applied
    || edited.ToString() != "{\"Enemy\": {\"$type\": \"number\", \"Speed\": {\"$value\": 150}, \"Range\": {\"$value\": \"{Enemy.Speed}\"}}}")
{
    Console.Error.WriteLine("browser-wasm smoke FAILED: the edits did not give the expected text: " + edited);
    return 1;
}

// T07.8.2: a token set, a handle, a reload from a string (the browser's reload path) and its change event.
var set = new TokenSet();
set.AddLayer(edited);
var speed = set.Single("Enemy.Speed");
var changed = 0;
set.Changed += e => changed += e.Changes.Count;
set.Reload(0, "{\"Enemy\": {\"$type\": \"number\", \"Speed\": {\"$value\": 160}, \"Range\": {\"$value\": \"{Enemy.Speed}\"}}}");
if (speed.Value != 160f || changed != 2 || set.GetDouble("Enemy.Range") != 160)
{
    Console.Error.WriteLine("browser-wasm smoke FAILED: the reload did not reach the handle and the alias.");
    return 1;
}

Console.WriteLine("browser-wasm smoke OK");
return 0;
