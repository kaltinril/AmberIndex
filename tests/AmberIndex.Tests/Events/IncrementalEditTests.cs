using System.Collections.Generic;
using System.Globalization;
using System.Linq;
using AmberIndex.Tests.Support;
using Shouldly;
using Xunit;

namespace AmberIndex.Tests.Events;

/// <summary>
/// T14.3.2: a number <c>SetValue</c> on a literal number token that nothing aliases, points into or inherits patches the
/// set's state in place instead of resolving every layer again. The full resolve is the oracle: after every edit the
/// patched set must equal a fresh set resolved from copies of the documents (values, raw text, listing, errors, handles),
/// and it must raise the same events as a set that resolves in full.
/// </summary>
public sealed class IncrementalEditTests
{
    private const string Base = """
        {
          "$type": "number",
          "speed": {"$value": 1}, "armor": {"$value": 2}, "boss": {"$value": "{speed}"},
          "ptr": {"$ref": "#/armor"}, "lone": {"$value": 3, "$foo": 1, "$description": "nobody refers to me"}, "vend": {"$type": "vendor", "$value": 1},
          "grid": {"$value": 4},
          "base": {"x": {"$value": 5}, "y": {"$value": 6}},
          "ext": {"$extends": "{base}", "z": {"$value": 7}},
          "accent": {"$root": {"$value": 8}, "dim": {"$value": 9}},
          "c": {"$type": "color", "$value": {"colorSpace": "srgb", "components": [0, 0, 0]}},
          "dup": {"$value": 10, "$value": 11},
          "deep": {"a": {"b": {"c": {"$value": 12}}}},
          "pad": {"$value": 13}, "chan": {"$value": 14}, "pos": {"$value": 15}, "pos2": {"$value": 16}, "raw": {"$value": 17},
          "gap": {"$type": "dimension", "$value": {"value": {"$ref": "#/pad/$value"}, "unit": "px"}},
          "tint": {"$type": "color", "$value": {"colorSpace": "lab", "components": [50, {"$ref": "#/chan/$value"}, 0]}},
          "fade": {"$type": "gradient", "$value": [{"color": {"colorSpace": "srgb", "components": [0, 0, 0]}, "position": "{pos}"}, {"color": {"colorSpace": "srgb", "components": [1, 1, 1]}, "position": {"$ref": "#/pos2/$value"}}]},
          "blob": {"$type": "vendor", "$value": {"n": {"$ref": "#/raw/$value"}}}
        }
        """;

    private const string Override = """{"grid": {"$value": 40}, "fresh": {"$type": "number", "$value": 41}, "deep": {"a": {"b": {"o": {"$value": 42}}}}}""";

    // Numbers nothing depends on, and numbers that an alias, a pointer, an $extends copy, or a {"$ref"} or alias inside
    // another token's value (a dimension, a color, a gradient stop, a raw vendor value) depends on.
    private static readonly (int Layer, string Path)[] Targets =
    [
        (0, "speed"), (0, "armor"), (0, "lone"), (0, "grid"), (0, "base.x"), (0, "base.y"), (0, "ext.z"), (0, "accent.$root"),
        (0, "accent.dim"), (0, "deep.a.b.c"), (1, "grid"), (1, "fresh"), (1, "deep.a.b.o"),
        (0, "pad"), (0, "chan"), (0, "pos"), (0, "pos2"), (0, "raw"),
    ];

    [Fact]
    public void Patched_edits_match_a_full_resolve()
    {
        var random = new SplitMix64(14_3_2);
        var (patched, patchedDocuments) = Set();
        var (full, fullDocuments) = Set();
        full.PatchEdits = false;
        var patchedLog = Record(patched);
        var fullLog = Record(full);

        for (var step = 0; step < 200; step++)
        {
            var (layer, path) = Targets[random.Next(Targets.Length)];
            var value = random.Next(4) switch
            {
                0 => random.Next(100),
                1 => random.Next(1000) / 8.0,
                2 => -random.Next(50),
                _ => 1e-3 * random.Next(10),
            };

            patchedDocuments[layer].SetValue(path, value).Applied.ShouldBeTrue($"{step}: {path}");
            fullDocuments[layer].SetValue(path, value).Applied.ShouldBeTrue($"{step}: {path}");

            var oracle = new TokenSet();
            foreach (var document in patchedDocuments)
            {
                oracle.AddLayer(TokenDocument.Load(document.ToUtf8Bytes()));
            }

            Describe(patched).ShouldBe(Describe(oracle), $"step {step}: {path} = {value}");
            patchedLog.ShouldBe(fullLog, $"step {step}: {path} = {value}");
        }

        patched.PatchedEdits.ShouldBeGreaterThan(50);
        full.PatchedEdits.ShouldBe(0);
    }

    // Tokens something depends on are never patched: aliases, pointers into them, inherited copies, a token in a cycle, and
    // the targets of a {"$ref"} or alias written inside another token's value.
    [Theory]
    [InlineData("speed")]
    [InlineData("armor")]
    [InlineData("base.x")]
    [InlineData("pad")]
    [InlineData("chan")]
    [InlineData("pos")]
    [InlineData("pos2")]
    [InlineData("raw")]
    public void A_token_something_depends_on_resolves_in_full(string path)
    {
        var (tokens, documents) = Set();

        documents[0].SetValue(path, 99).Applied.ShouldBeTrue();

        tokens.PatchedEdits.ShouldBe(0);
    }

    // A {"$ref"} inside a single-value typed value (a color component, a dimension's number, a cubicBezier coordinate) is a
    // dependency on the number it points at, as much as one inside a composite: a patch of that number would leave the
    // tokens reading it stale, with no event for them.
    [Fact]
    public void A_number_read_through_a_ref_inside_a_typed_value_updates_those_tokens_and_raises_their_events()
    {
        var document = TokenDocument.Load("""
            {
              "a": {"$type": "number", "$value": 0.25},
              "c": {"$type": "color", "$value": {"colorSpace": "srgb", "components": [{"$ref": "#/a/$value"}, 0, 0]}},
              "d": {"$type": "dimension", "$value": {"value": {"$ref": "#/a/$value"}, "unit": "px"}},
              "z": {"$type": "cubicBezier", "$value": [{"$ref": "#/a/$value"}, 0, 1, 1]}
            }
            """);
        var set = new TokenSet();
        set.AddLayer(document);
        var changedPaths = new List<string>();
        set.Changed += e => changedPaths.AddRange(e.Changes.Select(x => x.Path));
        var colorHandle = set.Color("c");
        var colorHandleEvents = 0;
        colorHandle.Changed += (_, _) => colorHandleEvents++;

        document.SetValue("a", 0.5).Applied.ShouldBeTrue();

        var oracle = new TokenSet();
        oracle.AddLayer(TokenDocument.Load(document.ToUtf8Bytes()));
        set.GetColor("c").Component0.ShouldBe(0.5);
        set.GetDimension("d").Value.ShouldBe(0.5);
        set.GetCubicBezier("z").X1.ShouldBe(0.5);
        colorHandle.Value.Component0.ShouldBe(0.5);
        colorHandleEvents.ShouldBe(1);
        changedPaths.ShouldBe(["a", "c", "d", "z"]);
        set.GetColor("c").ShouldBe(oracle.GetColor("c"));
        set.GetDimension("d").ShouldBe(oracle.GetDimension("d"));
        set.GetCubicBezier("z").ShouldBe(oracle.GetCubicBezier("z"));
        set.Errors.ShouldBeEmpty();
    }

    // The same dependency across layers: the {"$ref"} sites sit in layer 1 and the number they read is edited in layer 0,
    // so the pins that keep that number from being patched must come from every layer, not only the edited one.
    [Fact]
    public void A_number_read_through_a_ref_in_another_layer_updates_those_tokens_and_raises_their_events()
    {
        const string Numbers = """{"a": {"$type": "number", "$value": 0.25}, "b": {"$type": "number", "$value": 1}}""";
        const string Readers = """
            {
              "c": {"$type": "color", "$value": {"colorSpace": "srgb", "components": [{"$ref": "#/a/$value"}, 0, 0]}},
              "d": {"$type": "dimension", "$value": {"value": {"$ref": "#/a/$value"}, "unit": "px"}}
            }
            """;
        var (set, documents, log) = TwoLayers(Numbers, Readers, patch: true);
        var (full, fullDocuments, fullLog) = TwoLayers(Numbers, Readers, patch: false);

        documents[0].SetValue("a", 0.5).Applied.ShouldBeTrue();
        fullDocuments[0].SetValue("a", 0.5).Applied.ShouldBeTrue();

        var oracle = new TokenSet();
        foreach (var document in documents)
        {
            oracle.AddLayer(TokenDocument.Load(document.ToUtf8Bytes()));
        }

        set.PatchedEdits.ShouldBe(0);
        set.GetColor("c").Component0.ShouldBe(0.5);
        set.GetDimension("d").Value.ShouldBe(0.5);
        set.GetColor("c").ShouldBe(oracle.GetColor("c"));
        set.GetDimension("d").ShouldBe(oracle.GetDimension("d"));
        set.Errors.ShouldBeEmpty();
        set.GetTokens().Select(i => $"{i.Path} {i.Type} {i.LayerIndex} {i.IsInError} {set.GetRaw(i.Path).GetRawText()}")
            .ShouldBe(oracle.GetTokens().Select(i => $"{i.Path} {i.Type} {i.LayerIndex} {i.IsInError} {oracle.GetRaw(i.Path).GetRawText()}"));
        log[0].ShouldBe("set a, c, d");
        log.Skip(1).OrderBy(x => x, System.StringComparer.Ordinal).ShouldBe(["c", "d"]);
        log.ShouldBe(fullLog);
        full.PatchedEdits.ShouldBe(0);

        static (TokenSet Set, TokenDocument[] Documents, List<string> Log) TwoLayers(string numbers, string readers, bool patch)
        {
            var documents = new[] { TokenDocument.Load(numbers), TokenDocument.Load(readers) };
            var set = new TokenSet { PatchEdits = patch };
            foreach (var document in documents)
            {
                set.AddLayer(document);
            }

            var log = new List<string>();
            set.Changed += e => log.Add("set " + string.Join(", ", e.Changes.Select(x => x.Path)));
            set.Color("c").Changed += (_, _) => log.Add("c");
            set.Dimension("d").Changed += (_, _) => log.Add("d");
            return (set, documents, log);
        }
    }

    // The patched token's listing entry describes the edited text, as the oracle's does: its written value is the new
    // number, not the one the resolution read.
    [Fact]
    public void A_patched_token_s_listing_entry_shows_the_edited_text()
    {
        var document = TokenDocument.Load("""{"$type":"number","a":{"$value":1},"b":{"$value":2}}""");
        var tokens = new TokenSet();
        tokens.AddLayer(document);

        document.SetValue("a", 7).Applied.ShouldBeTrue();

        tokens.PatchedEdits.ShouldBe(1);
        tokens.GetDouble("a").ShouldBe(7);
        tokens.GetRaw("a").GetRawText().ShouldBe("7");
        tokens.TryGetInfo("a", out var info).ShouldBeTrue();
        info!.WrittenValue!.Value.GetRawText().ShouldBe("7");
        tokens.GetTokens().Single(i => i.Path == "a").WrittenValue!.Value.GetRawText().ShouldBe("7");
    }

    // A patch keeps every other token's node from the resolution, so its spans index that resolution's source, not the
    // patched one. Found by the long mutation run (seed 0xC0FFEE5EED case 4707): a long number set short, then a later token
    // set, read the shorter source past its end.
    [Fact]
    public void A_number_edit_after_a_patch_that_shortened_the_file_does_not_throw()
    {
        var document = TokenDocument.Load("""
            {
              "a": {"$type": "number", "$value": 1000000000000000000000000000000},
              "b": {"$type": "number", "$value": 2}
            }
            """);
        var tokens = new TokenSet();
        tokens.AddLayer(document);

        document.SetValue("a", 1).Applied.ShouldBeTrue();
        document.SetValue("b", 3).Applied.ShouldBeTrue();

        tokens.PatchedEdits.ShouldBe(2);
        tokens.GetDouble("a").ShouldBe(1);
        tokens.GetDouble("b").ShouldBe(3);
    }

    // The same stale spans located the value on a later line, so a finding after it on its own line went unseen and the
    // patch left that finding's column where the old, shorter value had put it.
    [Fact]
    public void A_finding_after_the_value_on_its_line_is_seen_after_a_patch_that_shortened_the_file()
    {
        var document = TokenDocument.Load("""
            {
              "a": {"$type": "number", "$value": 1000000000000000000000000000000000000000000000000000000000000000000000000000000000000000000000000000000000000000000000000},
              "b": {"$type": "number", "$value": 2}, "c": {"$type": "number", "$value": "{nowhere}"},
              "d": {"$type": "number", "$value": 4, "$description": "long enough to hold the stale offset of b, long enough to hold the stale offset of b, long enough to hold the stale offset of b, long enough to hold the stale offset of b, "}
            }
            """);
        var tokens = new TokenSet();
        tokens.AddLayer(document);

        document.SetValue("a", 1).Applied.ShouldBeTrue();
        document.SetValue("b", 12345).Applied.ShouldBeTrue();

        var oracle = new TokenSet();
        oracle.AddLayer(TokenDocument.Load(document.ToUtf8Bytes()));
        tokens.Errors.Select(e => $"{e.Kind} {e.Path} {e.Line}:{e.Column}")
            .ShouldBe(oracle.Errors.Select(e => $"{e.Kind} {e.Path} {e.Line}:{e.Column}"));
    }

    private static (TokenSet Tokens, TokenDocument[] Documents) Set()
    {
        var documents = new[] { TokenDocument.Load(Base), TokenDocument.Load(Override) };
        var set = new TokenSet();
        foreach (var document in documents)
        {
            set.AddLayer(document);
        }

        foreach (var (_, path) in Targets)
        {
            set.Double(path);
            set.Raw(path);
        }

        return (set, documents);
    }

    private static List<string> Describe(TokenSet set)
    {
        var lines = new List<string>();
        foreach (var info in set.GetTokens())
        {
            var value = info.IsGroup ? string.Empty
                : (set.TryGetDouble(info.Path, out var number) ? number.ToString("R", CultureInfo.InvariantCulture) : "-")
                  + " " + (set.TryGetRaw(info.Path, out var raw) ? raw.GetRawText() + " " + raw.Type : "-")
                  + " " + Typed(set, info.Path);
            lines.Add($"{info.Path} {info.IsGroup} {info.Type} {info.Kind} {info.Description} {info.IsDeprecated} {info.LayerIndex} {info.IsInherited} {info.IsInError} {value}");
        }

        foreach (var error in set.Errors)
        {
            lines.Add($"error {error.Kind} {error.Severity} {error.Path} {error.Line}:{error.Column} {error.LayerIndex}");
        }

        foreach (var (_, path) in Targets)
        {
            var state = set.Double(path).State;
            lines.Add($"handle {path} {state.Value.ToString("R", CultureInfo.InvariantCulture)} {state.IsInError} {set.Raw(path).Value.GetRawText()}");
        }

        return lines;
    }

    // The typed value, which a raw read does not show: a {"$ref"} inside the value reads as written, but resolves to the number it points at.
    private static string Typed(TokenSet set, string path) =>
        set.TryGetDimension(path, out var dimension) ? dimension.ToString()
        : set.TryGetColor(path, out var color) ? color.ToString()
        : set.TryGetGradient(path, out var gradient) ? gradient.ToString()
        : "-";

    private static List<string> Record(TokenSet set)
    {
        var log = new List<string>();
        set.Changed += e => log.Add("set " + string.Join(", ", e.Changes.Select(c => $"{c.Path} {c.Kind} {c.OldValue?.Raw.GetRawText()}->{c.NewValue?.Raw.GetRawText()}")));
        set.ErrorsChanged += e => log.Add("errors " + string.Join(", ", e.Errors.Select(x => $"{x.Kind} {x.Path} {x.Line}:{x.Column}")));
        foreach (var (_, path) in Targets)
        {
            set.Double(path).Changed += (old, now) => log.Add($"{path} {old.ToString("R", CultureInfo.InvariantCulture)}->{now.ToString("R", CultureInfo.InvariantCulture)}");
        }

        return log;
    }
}
