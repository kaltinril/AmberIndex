using System;
using System.Globalization;
using System.IO;
using AmberIndex;
using AmberIndex.Generators.PackageSmoke;

// The token file holds a non-standard boolean and a dimension in em, about which the core warns: the build, with warnings
// as errors, must still pass (phase-09 Decisions, F09.4).
var tokens = new TokenSet();
tokens.AddLayer(TokenDocument.Load(File.ReadAllText(Path.Combine(AppContext.BaseDirectory, "game.tokens.json"))));
SmokeTokens.Initialize(tokens);
if (SmokeTokens.Enemy.Speed.Value != 120f || SmokeTokens.Enemy.Range.Value != 120f || SmokeTokens.flags.godMode.Value.GetRawText() != "false")
{
    Console.Error.WriteLine("Generator package smoke FAILED: the generated accessors did not read the token file.");
    return 1;
}

Console.WriteLine("Generator package smoke OK: SmokeTokens.Enemy.Speed=" + SmokeTokens.Enemy.Speed.Value.ToString(CultureInfo.InvariantCulture) + ".");
return 0;
