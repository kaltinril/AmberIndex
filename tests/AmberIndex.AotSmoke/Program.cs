using System;
using System.Collections.Generic;
using System.Globalization;
using System.IO;
using System.Text;
using AmberIndex;

// T01.7.2, T03.11.2: load, edit and save under Native AOT, and compare the saved bytes with the golden text.
var valid = TokenDocument.Load("{\"Enemy\": {\"Speed\": {\"$value\": 120, \"$type\": \"number\"}}}");
if (valid.Errors.Count != 0)
{
    Console.Error.WriteLine("AOT smoke FAILED: the valid document reported " + valid.Errors.Count.ToString(CultureInfo.InvariantCulture) + " error(s).");
    return 1;
}

var truncated = TokenDocument.Load("{\"Enemy\": ");
if (truncated.Errors.Count != 1 || truncated.Errors[0].Kind != TokenErrorKind.MalformedJson)
{
    Console.Error.WriteLine("AOT smoke FAILED: the truncated document did not report exactly one MalformedJson error.");
    return 1;
}

const string Source =
    "{\n  \"Enemy\": {\n    \"$type\": \"number\",\n    \"Speed\": { \"$value\": 120 },\n    \"Base\": { \"$value\": 100 },\n"
    + "    \"Old\": { \"$value\": 1 }\n  },\n  \"brand\": { \"$type\": \"color\", \"primary\": { \"$value\": \"#fff\" } }\n}\n";
const string Golden =
    "{\n  \"Enemy\": {\n    \"$type\": \"number\",\n    \"Speed\": { \"$value\": 140 },\n    \"Base\": { \"$value\": 100 },\n"
    + "    \"Range\": { \"$value\": \"{Enemy.Base}\" }\n  },\n"
    + "  \"brand\": { \"$type\": \"color\", \"primary\": { \"$value\": {\"colorSpace\": \"srgb\", \"components\": [1, 0, 0]} } }\n}\n";

var document = TokenDocument.Load(Source);
var edits = new (string Name, Func<TokenEditResult> Edit)[]
{
    ("SetValue", () => document.SetValue("Enemy.Speed", 140)),
    ("Delete", () => document.Delete("Enemy.Old")),
    ("AddToken", () => document.AddToken("Enemy.Range", null, "300", null)),
    ("SetAlias", () => document.SetAlias("Enemy.Range", "Enemy.Base")),
    ("SetRawValue", () => document.SetRawValue("brand.primary", "{\"colorSpace\": \"srgb\", \"components\": [1, 0, 0]}")),
};
foreach (var (name, edit) in edits)
{
    var result = edit();
    if (!result.Applied)
    {
        Console.Error.WriteLine("AOT smoke FAILED: " + name + " was refused: " + result.Error.Message);
        return 1;
    }
}

using var saved = new MemoryStream();
document.Save(saved);
if (!saved.ToArray().AsSpan().SequenceEqual(Encoding.UTF8.GetBytes(Golden)))
{
    Console.Error.WriteLine("AOT smoke FAILED: the edited document saved as:\n" + Encoding.UTF8.GetString(saved.ToArray()));
    return 1;
}

// T01.7.2, F02.8, T02.11.2: resolve through a token set with an override layer; the base's alias follows the override,
// and the values read are printed.
var set = new TokenSet();
set.AddLayer(document);
set.AddLayer(TokenDocument.Load("{\"Enemy\": {\"Base\": {\"$value\": 250}}}"));
if (set.Errors.Count != 0 || set.GetDouble("Enemy.Speed") != 140 || set.GetInt32("Enemy.Range") != 250
    || !set.TryGetSingle("Enemy.Base", out var baseValue) || baseValue != 250f
    || set.GetRaw("brand.primary").Type != "color" || !set.TryGetInfo("Enemy", out var group) || !group.IsGroup
    || set.GetTokens().Count != 6)
{
    Console.Error.WriteLine("AOT smoke FAILED: the token set did not resolve as expected (" + set.Errors.Count.ToString(CultureInfo.InvariantCulture) + " error(s)).");
    return 1;
}

// F10.1 to F10.9: the single-value types read as typed values, a {"$ref"} inside a value substituted.
var typed = new TokenSet();
typed.AddLayer(TokenDocument.Load(
    "{\"half\": {\"$type\": \"number\", \"$value\": 0.5}, \"size\": {\"$type\": \"dimension\", \"$value\": {\"value\": 16, \"unit\": \"px\"}},"
    + " \"fast\": {\"$type\": \"duration\", \"$value\": {\"value\": 0.25, \"unit\": \"s\"}}, \"bold\": {\"$type\": \"fontWeight\", \"$value\": \"bold\"},"
    + " \"body\": {\"$type\": \"fontFamily\", \"$value\": [\"Inter\", \"sans-serif\"]}, \"ease\": {\"$type\": \"cubicBezier\", \"$value\": [0.42, 0, 0.58, 1]},"
    + " \"red\": {\"$type\": \"color\", \"$value\": {\"colorSpace\": \"srgb\", \"components\": [1, 0, {\"$ref\": \"#/half/$value\"}]}}}"));
if (typed.Errors.Count != 0 || typed.GetDimension("size") != new TokenDimension(16, TokenDimensionUnit.Px)
    || typed.GetDuration("fast").ToTimeSpan() != TimeSpan.FromMilliseconds(250) || typed.GetFontWeight("bold").Value != 700
    || typed.GetFontFamily("body").Names.Count != 2 || typed.GetCubicBezier("ease").X2 != 0.58
    || !typed.GetColor("red").TryToSrgbBytes(out var red, out var green, out var blue, out var alpha)
    || red != 255 || green != 0 || blue != 128 || alpha != 255)
{
    Console.Error.WriteLine("AOT smoke FAILED: the typed values did not resolve as expected (" + typed.Errors.Count.ToString(CultureInfo.InvariantCulture) + " error(s)).");
    return 1;
}

// F10.4 to F10.6: a composite with aliases inside, typed handles that follow a typed edit, and the edit's text.
var styled = TokenDocument.Load(
    "{\"c\": {\"$type\": \"color\", \"$value\": {\"colorSpace\": \"srgb\", \"components\": [1, 0, 0]}},"
    + " \"w\": {\"$type\": \"dimension\", \"$value\": {\"value\": 1, \"unit\": \"px\"}},"
    + " \"b\": {\"$type\": \"border\", \"$value\": {\"color\": \"{c}\", \"width\": \"{w}\", \"style\": \"solid\"}}}");
var composite = new TokenSet();
composite.AddLayer(styled);
var width = composite.Dimension("w");
var outline = composite.Border("b");
var widthChanges = 0;
width.Changed += (_, _) => widthChanges++;
if (composite.Errors.Count != 0 || outline.Value.Width.Value != 1 || !styled.SetValue("w", new TokenDimension(2, TokenDimensionUnit.Px)).Applied
    || width.Value.Value != 2 || outline.Value.Width.Value != 2 || widthChanges != 1
    || !styled.ToString().Contains("\"w\": {\"$type\": \"dimension\", \"$value\": {\"value\": 2, \"unit\": \"px\"}}"))
{
    Console.Error.WriteLine("AOT smoke FAILED: the composite, the typed handles or the typed edit did not work:" + Environment.NewLine + styled);
    return 1;
}

// F03.7: a rename across both layers rewrites the base's alias and keeps the override.
if (!set.Rename("Enemy.Base", "Floor").Applied || set.GetInt32("Enemy.Range") != 250 || set.GetInt32("Enemy.Floor") != 250
    || !document.ToString().Contains("\"{Enemy.Floor}\""))
{
    Console.Error.WriteLine("AOT smoke FAILED: the rename did not reach both layers:" + Environment.NewLine + document);
    return 1;
}

// T07.8.2: a handle, a reload from a stream, and the change events it raises.
var range = set.Int32("Enemy.Range");
var events = new List<string>();
set.Changed += e =>
{
    foreach (var change in e.Changes)
    {
        events.Add(change.Path + " " + change.OldValue!.Value.Number.ToString(CultureInfo.InvariantCulture) + "->" + change.NewValue!.Value.Number.ToString(CultureInfo.InvariantCulture));
    }
};
range.Changed += (old, now) => events.Add("handle " + old.ToString(CultureInfo.InvariantCulture) + "->" + now.ToString(CultureInfo.InvariantCulture));
set.Reload(1, new MemoryStream(Encoding.UTF8.GetBytes("{\"Enemy\": {\"Floor\": {\"$value\": 300}}}")));
if (range.Value != 300 || string.Join("; ", events) != "Enemy.Floor 250->300; Enemy.Range 250->300; handle 250->300")
{
    Console.Error.WriteLine("AOT smoke FAILED: the reload raised: " + string.Join("; ", events));
    return 1;
}

var created = TokenDocument.Create(new TokenFormatting { Indent = "\t" });
if (!created.AddGroup("a").Applied || created.ToString() != "{\n\t\"a\": {}\n}\n")
{
    Console.Error.WriteLine("AOT smoke FAILED: the created document gave:\n" + created);
    return 1;
}

// T09.2.2: accessors generated at compile time from game.tokens.json, bound to a token set of the same file.
var generated = new TokenSet();
generated.AddLayer(TokenDocument.Load(File.ReadAllText(Path.Combine(AppContext.BaseDirectory, "game.tokens.json"))));
AmberIndex.AotSmoke.SmokeTokens.Initialize(generated);
if (AmberIndex.AotSmoke.SmokeTokens.Enemy.Speed.Value != 120f || AmberIndex.AotSmoke.SmokeTokens.Enemy.Range.Value != 120f
    || AmberIndex.AotSmoke.SmokeTokens.brand.primary.Value.ColorSpace != TokenColorSpace.Srgb)
{
    Console.Error.WriteLine("AOT smoke FAILED: the generated accessors did not read the token file.");
    return 1;
}

// T05.4.4: an object written as tokens and an update from it, both by generated code.
var boss = new AmberIndex.AotSmoke.SmokeBoss();
var written = AmberIndex.AotSmoke.SmokeTokenContext.ToDocument(boss);
boss.Speed = 140;
var update = AmberIndex.AotSmoke.SmokeTokenContext.Update(written, boss);
if (written.Errors.Count != 0 || !update.Applied || update.Changed.Count != 1
    || written.ToString() != AmberIndex.AotSmoke.SmokeTokenContext.Expected.Replace("\"$value\": 120,", "\"$value\": 140,"))
{
    Console.Error.WriteLine("AOT smoke FAILED: the generated object writer gave:" + Environment.NewLine + written);
    return 1;
}

// T06.6.4: the written document read back into a new object, then kept up to date across a reload, by generated code.
var mappedSet = new TokenSet();
mappedSet.AddLayer(written);
var readBack = AmberIndex.AotSmoke.SmokeTokenContext.Create(mappedSet, string.Empty, out var copy);
var follower = new AmberIndex.AotSmoke.SmokeBoss();
using (var binding = AmberIndex.AotSmoke.SmokeTokenContext.Bind(follower, mappedSet, string.Empty))
{
    mappedSet.Reload(0, written.ToString().Replace("\"$value\": 140,", "\"$value\": 160,"));
    if (!readBack.Succeeded || copy.Speed != 140 || copy.Blink != TimeSpan.FromMilliseconds(250) || copy.Eye.SpreadRight != 1.5f
        || follower.Speed != 160 || binding.Last.AppliedMembers.Count != 1)
    {
        Console.Error.WriteLine("AOT smoke FAILED: the generated object reader gave Speed=" + copy.Speed.ToString(CultureInfo.InvariantCulture)
            + ", following Speed=" + follower.Speed.ToString(CultureInfo.InvariantCulture));
        return 1;
    }
}

var error = truncated.Errors[0];
Console.WriteLine(
    "AOT smoke OK: valid document has 0 errors; truncated document has MalformedJson at line "
    + error.Line.ToString(CultureInfo.InvariantCulture) + ", column " + error.Column.ToString(CultureInfo.InvariantCulture)
    + "; 5 edits saved byte for byte; a two-layer token set resolved Enemy.Speed=" + set.GetDouble("Enemy.Speed").ToString(CultureInfo.InvariantCulture)
    + ", Enemy.Base=" + baseValue.ToString(CultureInfo.InvariantCulture) + " (override), Enemy.Range=" + set.GetInt32("Enemy.Range").ToString(CultureInfo.InvariantCulture)
    + " (alias after the merge), " + set.GetTokens().Count.ToString(CultureInfo.InvariantCulture) + " entries listed; six typed values read; a typed edit reached typed handles; Enemy.Base renamed to Enemy.Floor in both layers; a reload raised " + string.Join("; ", events) + "; a created document edits; a generated object writer wrote and updated a document; a generated object reader created an object and followed a reload; generated accessors read Enemy.Speed=" + AmberIndex.AotSmoke.SmokeTokens.Enemy.Speed.Value.ToString(CultureInfo.InvariantCulture) + ".");
return 0;
