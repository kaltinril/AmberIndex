namespace AmberIndex.Cli.Tests.Support;

/// <summary>The token files the tests read, written out in full so each expected line and column can be counted.</summary>
internal static class TokenFiles
{
    public const string Base = """
        {
          "Enemy": {
            "$type": "number",
            "Speed": { "$value": 120 },
            "Spread": { "$value": 0.35 },
            "Boss": {
              "Speed": { "$value": "{Enemy.Speed}" }
            }
          },
          "color": {
            "accent": {
              "$type": "color",
              "$value": {
                "colorSpace": "srgb",
                "components": [1, 0.50, 0]
              }
            }
          }
        }

        """;

    public const string Hard = """
        {
          "Enemy": {
            "Speed": { "$value": 180 },
            "Armor": { "$value": 5 }
          }
        }

        """;

    // Line 3: a missing alias target; line 4: a token with no type anywhere.
    public const string Broken = """
        {
          "Enemy": {
            "Speed": { "$value": "{Enemy.Missing}", "$type": "number" },
            "Spread": { "$value": 0.35 }
          }
        }

        """;

    // A non-standard type is a warning, never an error.
    public const string WarningOnly = """
        {
          "Debug": { "$type": "boolean", "$value": true }
        }

        """;

    // Ends inside an object: malformed JSON, a problem of the whole document.
    public const string Truncated = "{\n  \"Speed\": {";

    public const string WithComment = """
        {
          // tuned by hand
          "Speed": { "$type": "number", "$value": 120 }
        }

        """;
}
