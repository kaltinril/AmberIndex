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

    /// <summary>A richer file for the inspector and the snapshots: every kind of value the editor shows differently.</summary>
    public const string Showcase = """
        {
          "brand": {
            "$type": "color",
            "$description": "The studio's palette",
            "amber": { "$value": { "colorSpace": "srgb", "components": [0.914, 0.541, 0.145], "hex": "#e98a25" }, "$description": "Primary accent" },
            "ink": { "$value": { "colorSpace": "srgb", "components": [0.122, 0.106, 0.086], "hex": "#1f1b16" } },
            "sky": { "$value": { "colorSpace": "srgb", "components": [0.255, 0.565, 0.902], "hex": "#4190e6" } },
            "highlight": { "$value": "{brand.amber}", "$description": "Selection and focus" }
          },
          "space": {
            "$type": "dimension",
            "small": { "$value": { "value": 4, "unit": "px" } },
            "medium": { "$value": { "value": 8, "unit": "px" } },
            "large": { "$value": { "value": 16, "unit": "px" } }
          },
          "motion": {
            "fast": { "$type": "duration", "$value": { "value": 120, "unit": "ms" } },
            "ease": { "$type": "cubicBezier", "$value": [0.2, 0, 0, 1] }
          },
          "elevation": {
            "card": {
              "$type": "shadow",
              "$value": { "color": { "colorSpace": "srgb", "components": [0, 0, 0], "alpha": 0.2 }, "offsetX": { "value": 0, "unit": "px" }, "offsetY": { "value": 4, "unit": "px" }, "blur": { "value": 12, "unit": "px" }, "spread": { "value": 0, "unit": "px" } },
              "$description": "Cards and popovers"
            }
          },
          "Enemy": {
            "$type": "number",
            "Speed": { "$value": 120, "$description": "Walk speed in pixels per second" },
            "Spread": { "$value": 0.35, "$deprecated": "Use Enemy.Cone" },
            "Run": { "$value": "{Enemy.Speed}" },
            "Broken": { "$value": "{Enemy.Missing}" }
          },
          "flags": {
            "debug": { "$type": "boolean", "$value": false }
          }
        }
        """;
}
