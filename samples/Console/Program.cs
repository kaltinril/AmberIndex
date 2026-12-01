using System;
using System.IO;
using AmberIndex;

// The token files are copied next to the program. A game would open them from its content folder, a
// TitleContainer stream or an HTTP response: TokenDocument.Load takes a Stream or a string too.
string folder = Path.Combine(AppContext.BaseDirectory, "tokens");

// 1. Load a base file and an override layer: the later layer wins by path, and aliases resolve after the merge.
var tokens = new TokenSet();
tokens.AddLayer(TokenDocument.LoadFile(Path.Combine(folder, "base.tokens.json")));
tokens.AddLayer(TokenDocument.LoadFile(Path.Combine(folder, "hard.tokens.json")));
Console.WriteLine($"Loaded {tokens.Layers.Count} layers with {tokens.Errors.Count} problems.");

// 2. Read resolved values by dot path. Problems in a file are never thrown: they are listed in tokens.Errors.
Console.WriteLine($"Enemy.Speed = {tokens.GetSingle("Enemy.Speed")} (the hard layer wins)");
Console.WriteLine($"Enemy.Boss.Speed = {tokens.GetSingle("Enemy.Boss.Speed")} (an alias to Enemy.Speed)");
TokenDimension body = tokens.GetDimension("size.body");
Console.WriteLine($"size.gap = {tokens.GetDimension("size.gap").ToPixels(rootFontSizePixels: 16)} px; size.body = {body.ToPixels(rootFontSizePixels: 16)} px ({body.Value} rem)");
if (tokens.GetColor("color.accent").TryToSrgbBytes(out byte red, out byte green, out byte blue, out byte alpha))
{
    Console.WriteLine($"color.accent = rgba({red}, {green}, {blue}, {alpha})");
}

Console.WriteLine($"motion.fast = {tokens.GetDuration("motion.fast").ToTimeSpan().TotalMilliseconds} ms");

// 3. A handle for per-frame reads, and change events for exactly what changed.
SingleTokenHandle speed = tokens.Single("Enemy.Speed");
tokens.Changed += e =>
{
    foreach (TokenChange change in e.Changes)
    {
        Console.WriteLine($"  changed: {change.Path}");
    }
};
speed.Changed += (old, now) => Console.WriteLine($"  handle: Enemy.Speed {old} -> {now}");

Console.WriteLine("Reloading the hard layer with a faster enemy:");
tokens.Reload(1, """{ "Enemy": { "Speed": { "$value": 240 } } }""");
Console.WriteLine($"speed.Value = {speed.Value}");

// 4. Edit the base file. The set sees the edit at once; an edit that would break the file is refused, unchanged.
TokenDocument baseFile = tokens.Layers[0];
Console.WriteLine("Setting Enemy.Spread to 0.5 in the base file:");
TokenEditResult result = baseFile.SetValue("Enemy.Spread", 0.5);
Console.WriteLine($"  applied: {result.Applied}");

TokenEditResult refused = baseFile.SetAlias("Enemy.Spread", "Enemy.Nowhere");
Console.WriteLine($"Aliasing Enemy.Spread to Enemy.Nowhere: applied {refused.Applied}, refused with {refused.Error?.Kind}");

// 5. Save. Only the edited value changed: the comment, the layout and every other byte are as they were. Save(stream)
// writes these bytes; this sample prints them instead of overwriting its own input.
Console.WriteLine("The base file as it would be saved:");
Console.Write(baseFile.ToString());
