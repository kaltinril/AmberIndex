using System.Linq;
using System.Threading.Tasks;
using AmberIndex.Editor.Core.Tests.Support;
using Shouldly;
using Xunit;

namespace AmberIndex.Editor.Core.Tests;

/// <summary>
/// F19.4: "uses", the alias chain from the selected token to its final value with the resolved value at each step, and
/// "used by", every token whose value names it, aliases inside composite values included; and the alias picker's
/// candidates (F19.6): compatible types only, never the token itself or one that would close a cycle.
/// </summary>
public sealed class ReferencesTests
{
    private const string Game = """
        {
          "base": { "$type": "number", "$value": 120 },
          "fast": { "$type": "number", "$value": "{base}" },
          "faster": { "$value": "{fast}" },
          "fastest": { "$type": "number", "$value": "{faster}" },
          "other": { "$type": "number", "$value": 3 },
          "gap": { "$type": "dimension", "$value": { "value": 4, "unit": "px" } },
          "tint": { "$type": "color", "$value": { "colorSpace": "srgb", "components": [1, 0, 0] } },
          "lift": { "$type": "shadow", "$value": [{ "color": "{tint}", "offsetX": "{gap}", "offsetY": "0px", "blur": "{gap}", "spread": "0px" }] },
          "ui": {
            "$type": "number",
            "scale": { "$value": "{base}" },
            "inner": { "$value": 2 },
            "loose": { "$value": 5 }
          },
          "zoom": { "$type": "number", "$value": "{ui.inner}" }
        }
        """;

    [Fact]
    public async Task Uses_is_the_alias_chain_to_the_final_value_with_the_resolved_value_at_each_step()
    {
        var editor = await Editors.OpenAsync(Game);

        editor.Select("fastest");

        var uses = editor.Details.ShouldNotBeNull().Uses;
        uses.Select(s => s.Path).ShouldBe(["faster", "fast", "base"]);
        uses.Select(s => s.Value).ShouldBe(["120", "120", "120"]);
        uses.Select(s => s.Alias).ShouldBe(["{fast}", "{base}", null]);
        uses.ShouldAllBe(s => s.Exists);
    }

    [Fact]
    public async Task Uses_is_empty_for_a_literal_and_ends_at_a_missing_target()
    {
        var editor = await Editors.OpenAsync("""{ "a": { "$type": "number", "$value": 1 }, "b": { "$type": "number", "$value": "{nowhere}" } }""");

        editor.Select("a");
        editor.Details.ShouldNotBeNull().Uses.ShouldBeEmpty();

        editor.Select("b");
        var step = editor.Details.ShouldNotBeNull().Uses.ShouldHaveSingleItem();
        step.Path.ShouldBe("nowhere");
        step.Exists.ShouldBeFalse();
        step.Value.ShouldBeNull();
    }

    [Fact]
    public async Task Uses_stops_at_a_cycle()
    {
        var editor = await Editors.OpenAsync("""{ "a": { "$type": "number", "$value": "{b}" }, "b": { "$type": "number", "$value": "{a}" } }""");

        editor.Select("a");

        editor.Details.ShouldNotBeNull().Uses.Select(s => s.Path).ShouldBe(["b"]);
    }

    [Fact]
    public async Task UsedBy_lists_every_token_whose_value_names_it_including_aliases_inside_composite_values()
    {
        var editor = await Editors.OpenAsync(Game);

        editor.Select("base");
        editor.Details.ShouldNotBeNull().UsedBy.ShouldBe(["fast", "ui.scale"]);

        editor.Select("gap");
        editor.Details.ShouldNotBeNull().UsedBy.ShouldBe(["lift"]);

        editor.Select("tint");
        editor.Details.ShouldNotBeNull().UsedBy.ShouldBe(["lift"]);

        editor.Select("other");
        editor.Details.ShouldNotBeNull().UsedBy.ShouldBeEmpty();
    }

    [Fact]
    public async Task Uses_and_UsedBy_follow_ref_pointers_as_well_as_aliases()
    {
        const string Json = """
            {
              "base": { "$type": "number", "$value": 120 },
              "viaRef": { "$ref": "#/base" },
              "viaValueRef": { "$type": "number", "$value": { "$ref": "#/viaRef/$value" } },
              "gap": { "$type": "dimension", "$value": { "value": 4, "unit": "px" } },
              "tint": { "$type": "color", "$value": { "colorSpace": "srgb", "components": [1, 0, 0] } },
              "frame": { "$type": "border", "$value": { "color": { "$ref": "#/tint/$value" }, "width": "{gap}", "style": "solid" } }
            }
            """;
        var editor = await Editors.OpenAsync(Json);

        editor.Select("viaValueRef");
        var uses = editor.Details.ShouldNotBeNull().Uses;
        uses.Select(s => s.Path).ShouldBe(["viaRef", "base"]);
        uses.Select(s => s.Value).ShouldBe(["120", "120"]);
        uses.ShouldAllBe(s => s.Exists);

        editor.Select("base");
        editor.Details.ShouldNotBeNull().UsedBy.ShouldBe(["viaRef"]);
        editor.Select("viaRef");
        editor.Details.ShouldNotBeNull().UsedBy.ShouldBe(["viaValueRef"]);
        editor.Select("tint");
        editor.Details.ShouldNotBeNull().UsedBy.ShouldBe(["frame"]);
        editor.Select("gap");
        editor.Details.ShouldNotBeNull().UsedBy.ShouldBe(["frame"]);
    }

    [Fact]
    public async Task A_group_is_used_by_the_tokens_outside_it_that_name_anything_in_it()
    {
        var editor = await Editors.OpenAsync(Game);

        editor.Select("ui");

        editor.Details.ShouldNotBeNull().UsedBy.ShouldBe(["zoom"]);
        editor.Details.Uses.ShouldBeEmpty();
    }

    [Fact]
    public async Task References_follow_edits()
    {
        var editor = await Editors.OpenAsync(Game);
        editor.Select("other");

        editor.SetAlias("base").ShouldBeTrue(editor.EditMessage);

        editor.Details.ShouldNotBeNull().Uses.Single().Path.ShouldBe("base");
        editor.Select("base");
        editor.Details.ShouldNotBeNull().UsedBy.ShouldBe(["fast", "other", "ui.scale"]);
    }

    [Fact]
    public async Task Alias_candidates_have_the_token_s_own_type_and_exclude_itself_and_cycles()
    {
        var editor = await Editors.OpenAsync(Game);

        editor.Select("fast");

        // fastest and faster reach fast, so naming them would close a cycle.
        editor.GetAliasCandidates().Select(n => n.Path).ShouldBe(["base", "other", "ui.inner", "ui.loose", "ui.scale", "zoom"]);
    }

    [Fact]
    public async Task A_token_without_its_own_type_that_nothing_names_may_alias_any_type()
    {
        var editor = await Editors.OpenAsync(Game);

        editor.Select("ui.loose");

        editor.GetAliasCandidates().Select(n => n.Path).ShouldBe(["base", "fast", "faster", "fastest", "gap", "lift", "other", "tint", "ui.inner", "ui.scale", "zoom"]);
    }

    [Fact]
    public async Task A_token_without_its_own_type_that_others_name_keeps_its_type()
    {
        var editor = await Editors.OpenAsync(Game);

        // fastest names faster and has its own number type, so faster must stay a number.
        editor.Select("faster");

        editor.GetAliasCandidates().Select(n => n.Path).ShouldBe(["base", "fast", "other", "ui.inner", "ui.loose", "ui.scale", "zoom"]);
    }

    [Fact]
    public async Task Alias_candidates_are_fuzzy_filtered_and_ranked_by_a_query()
    {
        var editor = await Editors.OpenAsync(Game);
        editor.Select("other");

        editor.GetAliasCandidates("in").Select(n => n.Path).First().ShouldBe("ui.inner");
        editor.GetAliasCandidates("uisc").Select(n => n.Path).ShouldBe(["ui.scale"]);
        editor.GetAliasCandidates("xyz").ShouldBeEmpty();
    }

    [Fact]
    public async Task A_group_or_nothing_selected_has_no_alias_candidates()
    {
        var editor = await Editors.OpenAsync(Game);
        editor.GetAliasCandidates().ShouldBeEmpty();

        editor.Select("ui");
        editor.GetAliasCandidates().ShouldBeEmpty();
    }

    [Theory]
    [InlineData("faster")]
    [InlineData("ui.loose")]
    [InlineData("fast")]
    public async Task Every_alias_candidate_is_accepted_by_SetAlias(string path)
    {
        var editor = await Editors.OpenAsync(Game);
        editor.Select(path);

        foreach (var candidate in editor.GetAliasCandidates().Select(n => n.Path).ToList())
        {
            editor.Select(path);
            editor.SetAlias(candidate).ShouldBeTrue($"{candidate}: {editor.EditMessage}");

            // The current target changes nothing, so it leaves nothing to undo.
            var changed = editor.Document.ShouldNotBeNull().ToString() != Game;
            editor.Undo().ShouldBe(changed);
            editor.Document.ToString().ShouldBe(Game);
        }
    }
}
