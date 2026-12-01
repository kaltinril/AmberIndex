using System;
using System.IO;
using System.Text;
using AmberIndex;

// A game opens its token files as streams (a TitleContainer stream, an HTTP response or a file); TokenDocument.Load
// takes the stream and never needs a path.
string folder = Path.Combine(AppContext.BaseDirectory, "tokens");
var tokens = new TokenSet();
using (Stream baseFile = File.OpenRead(Path.Combine(folder, "base.tokens.json")))
using (Stream hardFile = File.OpenRead(Path.Combine(folder, "hard.tokens.json")))
{
    tokens.AddLayer(TokenDocument.Load(baseFile));
    tokens.AddLayer(TokenDocument.Load(hardFile));
}

// Handles for per-frame reads: the hard layer wins, and the boss's alias follows it.
SingleTokenHandle speed = tokens.Single("Enemy.Speed");
SingleTokenHandle bossSpeed = tokens.Single("Enemy.Boss.Speed");
int changes = 0;
speed.Changed += (_, _) => changes++;
bossSpeed.Changed += (_, _) => changes++;
float before = speed.Value;

// Reload the hard layer from a stream, as a game does when the file changes.
using (Stream edited = new MemoryStream(Encoding.UTF8.GetBytes("""{ "Enemy": { "Speed": { "$value": 240 } } }""")))
{
    tokens.Reload(1, edited);
}

if (tokens.Errors.Count != 0 || before != 180f || speed.Value != 240f || bossSpeed.Value != 240f || changes != 2)
{
    Console.Error.WriteLine($"Package spike FAILED: errors {tokens.Errors.Count}, speed {before} -> {speed.Value}, boss {bossSpeed.Value}, {changes} change events.");
    return 1;
}

Console.WriteLine($"Package spike OK: Enemy.Speed {before} -> {speed.Value} after reloading the hard layer, and the boss's alias followed.");
return 0;
