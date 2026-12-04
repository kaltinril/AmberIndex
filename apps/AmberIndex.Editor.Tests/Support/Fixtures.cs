namespace AmberIndex.Editor.Tests.Support;

/// <summary>Token files the tests open, held in memory.</summary>
internal static class Fixtures
{
    /// <summary>A small game file: numbers, an alias, a color, a deprecated token and a description.</summary>
    public const string Game = """
        {
          "Enemy": {
            "$type": "number",
            "Speed": { "$value": 120, "$description": "Walk speed in pixels per second" },
            "Spread": { "$value": 0.35, "$deprecated": "Use Enemy.Cone" },
            "Run": { "$value": "{Enemy.Speed}" }
          },
          "color": {
            "accent": { "$type": "color", "$value": { "colorSpace": "srgb", "components": [1, 0.5, 0] } }
          }
        }
        """;

    /// <summary>A file with an alias to a token that does not exist.</summary>
    public const string Broken = """
        {
          "Enemy": {
            "$type": "number",
            "Speed": { "$value": 120 },
            "Broken": { "$value": "{Enemy.Missing}" }
          }
        }
        """;
}
