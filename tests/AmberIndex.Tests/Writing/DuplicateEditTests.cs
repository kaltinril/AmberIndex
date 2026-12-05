using System;
using System.Collections.Generic;
using System.Linq;
using System.Text;
using AmberIndex.Tests.Support;
using Shouldly;
using Xunit;

namespace AmberIndex.Tests.Writing;

/// <summary>
/// Duplicating a token or group: its member's text is written again, verbatim, as a sibling right after it under a new
/// name ($extensions, $extends, unknown members, comments inside it and number text included, nothing lost), and the rest
/// of the document is unchanged; aliases inside the copy keep naming what they named. A name that is taken or invalid, a
/// path that names nothing, or a copy that would add an error is refused with the document unchanged.
/// </summary>
public sealed class DuplicateEditTests
{
    private const string Three = """
        {
          "Enemy": {
            "$type": "number",
            "Speed": {
              "$value": 120
            },
            "Spread": {
              "$value": 1.50,
              "$description": "Bullet spread."
            },
            "Range": {
              "$value": 300
            }
          }
        }

        """;

    private const string Group = """
        {
          "base": {
            "$type": "number",
            "Hp": { "$value": 10 }
          },
          "Enemy": {
            "$type": "number",
            "$description": "Enemies",
            "$extends": "{base}",
            "Speed": { "$value": 120 },
            "Chase": { "$value": "{Enemy.Speed}" },
            "Boss": {
              "Health": { "$value": 9e2 }
            }
          },
          "Hud": { "$type": "number", "Scale": { "$value": 1 } }
        }

        """;

    private const string GroupCopy = """
          "Foe": {
            "$type": "number",
            "$description": "Enemies",
            "$extends": "{base}",
            "Speed": { "$value": 120 },
            "Chase": { "$value": "{Enemy.Speed}" },
            "Boss": {
              "Health": { "$value": 9e2 }
            }
          },

        """;

    private const string Verbatim = """
        {
          "Enemy": {
            "$type": "number",
            // Speed in px per second.
            "Speed": {
              "$value": 1.50, // fast
              "$extensions": { "com.example.tool": { "curve": [0, 0.5, 1] } },
              "$vendor": true,
              "comment": "tuned by hand"
            }, // after Speed
            "Range": { "$value": 300 }
          }
        }

        """;

    private const string VerbatimCopy = """
            "Fast": {
              "$value": 1.50, // fast
              "$extensions": { "com.example.tool": { "curve": [0, 0.5, 1] } },
              "$vendor": true,
              "comment": "tuned by hand"
            },

        """;

    private const string TrailingCommas = """
        {
          "Enemy": {
            "$type": "number",
            "Speed": { "$value": 120, },
            "Range": { "$value": 300, },
          },
        }

        """;

    private const string SingleLine = """
        {
          "Enemy": { "$type": "number", "Speed": { "$value": 120 }, "Range": { "$value": 300 } }
        }

        """;

    // Each pair: the before text, the edit's path and new name, the after text, and whether only the lenient mode can load
    // it (comments, unknown members and trailing commas are errors under Strict, so a copy of them adds errors there).
    private static readonly Dictionary<string, (string Before, string Path, string NewName, string After, bool LenientOnly)> Pairs = new(StringComparer.Ordinal)
    {
        ["first"] = (Three, "Enemy.Speed", "Speed copy", Insert(Three, "    \"Spread\"", "    \"Speed copy\": {\n      \"$value\": 120\n    },\n"), false),
        ["middle"] = (Three, "Enemy.Spread", "Spread copy", Insert(Three, "    \"Range\"", "    \"Spread copy\": {\n      \"$value\": 1.50,\n      \"$description\": \"Bullet spread.\"\n    },\n"), false),
        ["last"] = (Three, "Enemy.Range", "Range copy", Three.Replace("      \"$value\": 300\n    }\n", "      \"$value\": 300\n    },\n    \"Range copy\": {\n      \"$value\": 300\n    }\n"), false),
        ["group"] = (Group, "Enemy", "Foe", Insert(Group, "  \"Hud\"", GroupCopy), false),
        ["verbatim"] = (Verbatim, "Enemy.Speed", "Fast", Insert(Verbatim, "    \"Range\"", VerbatimCopy), true),
        ["trailing commas"] = (TrailingCommas, "Enemy.Range", "Reach", Insert(TrailingCommas, "  },\n}", "    \"Reach\": { \"$value\": 300, },\n"), true),
        ["single line"] = (SingleLine, "Enemy.Speed", "Pace", SingleLine.Replace("120 }, ", "120 }, \"Pace\": { \"$value\": 120 }, "), false),
    };

    public static TheoryData<string, string> PairVariants()
    {
        var data = new TheoryData<string, string>();
        foreach (var name in Pairs.Keys)
        {
            foreach (var variant in new[] { "LF", "CRLF", "BOM" })
            {
                data.Add(name, variant);
            }
        }

        return data;
    }

    private static string Insert(string text, string before, string inserted)
    {
        var at = text.IndexOf(before, StringComparison.Ordinal);
        at.ShouldBeGreaterThan(0, before);
        return text.Insert(at, inserted);
    }

    private static byte[] Variant(string text, string variant) => Encoding.UTF8.GetBytes(variant switch
    {
        "CRLF" => text.Replace("\n", "\r\n"),
        "BOM" => "﻿" + text,
        _ => text,
    });

    [Theory]
    [MemberData(nameof(PairVariants))]
    public void Duplicate_writes_the_member_s_text_again_right_after_it_byte_for_byte(string name, string variant)
    {
        var (before, path, newName, after, lenientOnly) = Pairs[name];

        EditPairs.Check($"{name} ({variant})", Variant(before, variant), Variant(after, variant), d => d.Duplicate(path, newName), lenientOnly);
    }

    [Fact]
    public void Only_the_inserted_text_changes()
    {
        var document = TokenDocument.Load(Verbatim);
        var before = document.ToUtf8Bytes();

        document.Duplicate("Enemy.Speed", "Fast").Applied.ShouldBeTrue();

        var at = Encoding.UTF8.GetByteCount(Verbatim.Substring(0, Verbatim.IndexOf("    \"Range\"", StringComparison.Ordinal)));
        EditAssert.ConfinedTo(before, document.ToUtf8Bytes(), at, 0, Encoding.UTF8.GetBytes(VerbatimCopy));
    }

    [Fact]
    public void Aliases_inside_a_copied_group_keep_naming_what_they_named()
    {
        var set = new TokenSet();
        var document = TokenDocument.Load(Group);
        set.AddLayer(document);

        document.Duplicate("Enemy", "Foe").Error.ShouldBeNull();

        set.TryGetInfo("Foe.Chase", out var chase).ShouldBeTrue();
        chase!.WrittenValue!.Value.GetRawText().ShouldBe("\"{Enemy.Speed}\"");
        set.GetDouble("Foe.Hp").ShouldBe(10, "the copy keeps its $extends");
        set.GetDouble("Foe.Boss.Health").ShouldBe(900);
        set.Errors.ShouldBeEmpty();
    }

    [Fact]
    public void A_duplicate_in_a_set_raises_events_for_the_new_tokens_only()
    {
        var set = new TokenSet();
        var document = TokenDocument.Load(Three);
        set.AddLayer(document);
        var changed = new List<string>();
        set.Changed += e => changed.AddRange(e.Changes.Select(c => c.Path));

        document.Duplicate("Enemy.Spread", "Aim").Error.ShouldBeNull();

        changed.ShouldBe(["Enemy.Aim"]);
        set.GetDouble("Enemy.Aim").ShouldBe(1.5);
    }

    [Theory]
    [InlineData("Spread")]
    [InlineData("Range")]
    public void A_name_its_group_already_has_is_refused(string newName)
    {
        var document = TokenDocument.Load(Three);

        EditAssert.Refused(document, d => d.Duplicate("Enemy.Speed", newName), TokenErrorKind.DuplicateKey).Path.ShouldBe("Enemy.Speed");
    }

    [Theory]
    [InlineData("")]
    [InlineData("a.b")]
    [InlineData("$copy")]
    [InlineData("{copy}")]
    [InlineData("$root")]
    public void An_invalid_name_is_refused(string newName)
    {
        var document = TokenDocument.Load(Three);

        EditAssert.Refused(document, d => d.Duplicate("Enemy.Speed", newName), TokenErrorKind.InvalidName).Path.ShouldBe("Enemy.Speed");
    }

    [Theory]
    [InlineData("")]
    [InlineData("missing")]
    [InlineData("Enemy.Speed.$value")]
    [InlineData("enemy.speed")]
    public void A_path_that_names_no_token_or_group_or_the_root_is_refused(string path)
    {
        var document = TokenDocument.Load(Three);

        EditAssert.Refused(document, d => d.Duplicate(path, "Copy"), TokenErrorKind.PathNotFound).Path.ShouldBe(path);
    }

    [Fact]
    public void A_token_that_exists_only_through_extends_is_refused()
    {
        var document = TokenDocument.Load(Group);

        EditAssert.Refused(document, d => d.Duplicate("Enemy.Hp", "Life"), TokenErrorKind.PathNotFound);
    }

    [Fact]
    public void A_duplicated_path_is_refused()
    {
        var document = TokenDocument.Load("""{"a": {"$type": "number", "$value": 1}, "a": {"$type": "number", "$value": 2}}""");

        EditAssert.Refused(document, d => d.Duplicate("a", "b"), TokenErrorKind.DuplicateKey);
    }

    [Fact]
    public void A_copy_of_a_dangling_alias_is_refused()
    {
        var document = TokenDocument.Load("""{"a": {"$type": "number", "$value": "{nowhere}"}, "b": {"$type": "number", "$value": 2}}""");

        EditAssert.Refused(document, d => d.Duplicate("a", "c"), TokenErrorKind.MissingAliasTarget);
    }

    [Fact]
    public void A_group_s_root_token_is_copied_as_a_token_of_that_group()
    {
        var document = TokenDocument.Load("""{"accent": {"$root": {"$type": "number", "$value": 1}}}""");

        document.Duplicate("accent.$root", "strong").Error.ShouldBeNull();

        document.ToString().ShouldBe("""{"accent": {"$root": {"$type": "number", "$value": 1}, "strong": {"$type": "number", "$value": 1}}}""");
    }

    [Fact]
    public void Null_arguments_throw()
    {
        var document = TokenDocument.Load(Three);

        Should.Throw<ArgumentNullException>(() => document.Duplicate(null!, "x")).ParamName.ShouldBe("path");
        Should.Throw<ArgumentNullException>(() => document.Duplicate("Enemy.Speed", null!)).ParamName.ShouldBe("newName");
    }
}
