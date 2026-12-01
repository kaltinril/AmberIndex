using System;
using System.IO;
using System.Text;
using AmberIndex;
using UnityEngine;

// AmberIndex Unity smoke (F16.5): loads a layered token set from a TextAsset and a stream, reads values through the
// core API, a cached handle and the generated accessors (GameTokens, from the roslyn3.8 generator), and reloads through
// Reload(layerIndex, stream). The player runs it at start-up, writes the report next to the executable and quits.
public static class AmberIndexSmoke
{
    public const string Sentinel = "AmberIndex Unity smoke OK";

    [RuntimeInitializeOnLoadMethod(RuntimeInitializeLoadType.AfterSceneLoad)]
    private static void RunInPlayer()
    {
        if (Application.isEditor)
        {
            return;
        }

        int code = Run(out string report);
        Debug.Log(report);
        File.WriteAllText(Path.Combine(Path.GetDirectoryName(Application.dataPath), "amberindex-smoke.txt"), report);
        Application.Quit(code);
    }

    public static int Run(out string report)
    {
        try
        {
            TextAsset asset = Resources.Load<TextAsset>("game.tokens");
            Check(asset != null, "the TextAsset game.tokens did not load");

            var tokens = new TokenSet();
            tokens.AddLayer(TokenDocument.Load(asset.text));
            tokens.AddLayer(TokenDocument.Load(Utf8("{ \"Enemy\": { \"Speed\": { \"$value\": 130 } } }")));
            Check(tokens.Errors.Count == 0, "load errors: " + tokens.Errors.Count);
            Check(tokens.GetSingle("Enemy.Speed") == 130f, "GetSingle(Enemy.Speed) = " + tokens.GetSingle("Enemy.Speed"));
            Check(tokens.GetSingle("Enemy.Range") == 130f, "the alias did not resolve after the merge");

            SingleTokenHandle speed = tokens.Single("Enemy.Speed");
            int handleChanges = 0;
            speed.Changed += (before, after) => handleChanges++;
            int setChanges = 0;
            tokens.Changed += e => setChanges += e.Changes.Count;

            GameTokens.Initialize(tokens);
            Check(GameTokens.Enemy.Speed.Value == 130f, "GameTokens.Enemy.Speed = " + GameTokens.Enemy.Speed.Value);
            TokenDimension gap = GameTokens.space.gap.Value;
            Check(gap.Value == 4d && gap.Unit == TokenDimensionUnit.Px, "GameTokens.space.gap = " + gap);
            Check(GameTokens.brand.primary.Value.TryToSrgbBytes(out byte red, out byte _, out byte blue, out byte alpha)
                && red == 255 && blue == 0 && alpha == 255, "brand.primary did not convert to sRGB bytes");

            tokens.Reload(1, Utf8("{ \"Enemy\": { \"Speed\": { \"$value\": 150 } } }"));
            Check(speed.Value == 150f && GameTokens.Enemy.Range.Value == 150f, "the reload did not update the handles");
            Check(handleChanges == 1 && setChanges == 2, "change events: handle " + handleChanges + ", set " + setChanges);

            tokens.Reload(1, "{ \"Enemy\": ");
            Check(speed.Value == 150f && tokens.Errors.Count > 0, "a broken reload did not keep the last good value");

            // The writer and the number parser and formatter on Unity's class library: a load and save with no edit is
            // byte-identical (CRLF, a comment, a trailing comma), and an edit changes only the number text.
            string source = "{\r\n  // comment\r\n  \"a\": { \"$type\": \"number\", \"x\": { \"$value\": 1.50 }, \"y\": { \"$value\": 3.4028235e38 }, \"z\": { \"$value\": -0.0001 }, },\r\n}\r\n";
            TokenDocument document = TokenDocument.Load(source);
            Check(document.ToString() == source, "the round trip was not byte-identical");
            Check(document.SetValue("a.x", 0.1f).Applied && document.SetValue("a.z", 1e-7).Applied, "an edit was refused");
            Check(document.ToString() == source.Replace("1.50", "0.1").Replace("-0.0001", "1e-7"), "edited text: " + document);
            var numbers = new TokenSet();
            numbers.AddLayer(document);
            Check(numbers.GetSingle("a.y") == 3.4028235e38f && numbers.GetSingle("a.z") == 1e-7f, "number parse");

            report = Sentinel + ": Speed 130 -> 150, gap " + gap + ", on " + (Application.isEditor ? "Editor" : "player")
                + " " + Application.unityVersion + ", " + Environment.Version;
            return 0;
        }
        catch (Exception e)
        {
            report = "AmberIndex Unity smoke FAILED: " + e;
            return 1;
        }
    }

    private static MemoryStream Utf8(string json) => new MemoryStream(Encoding.UTF8.GetBytes(json));

    private static void Check(bool condition, string message)
    {
        if (!condition)
        {
            throw new InvalidOperationException(message);
        }
    }
}
