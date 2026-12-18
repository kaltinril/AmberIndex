using System;
using System.Collections.Generic;
using System.Linq;
using System.Threading.Tasks;
using AmberIndex.Editor.Core.Tests.Support;
using Shouldly;
using Xunit;

namespace AmberIndex.Editor.Core.Tests;

/// <summary>F19.2 (T19.2.1): an ordered stack of open files; a later layer wins by path, and one layer is active.</summary>
public sealed class LayerStackTests
{
    private const string Other = """{ "Boss": { "$type": "number", "Speed": { "$value": 7 } } }""";

    [Fact]
    public async Task One_open_file_is_a_stack_of_one_active_layer()
    {
        var editor = await Editors.OpenAsync(Stacks.Base);

        var layer = editor.Layers.ShouldHaveSingleItem();
        editor.ActiveLayer.ShouldBeSameAs(layer);
        layer.IsActive.ShouldBeTrue();
        layer.Document.ShouldBeSameAs(editor.Document);
        layer.FileName.ShouldBe("game.tokens.json");
        layer.IsUntitled.ShouldBeFalse();
        layer.IsDirty.ShouldBeFalse();
        editor.IsStack.ShouldBeFalse();
    }

    [Fact]
    public async Task An_added_layer_goes_on_top_becomes_active_and_wins()
    {
        var editor = await Stacks.OpenAsync();

        editor.Layers.Select(l => l.FileName).ShouldBe([Stacks.BaseName, Stacks.HardName]);
        editor.IsStack.ShouldBeTrue();
        editor.ActiveLayer.ShouldBeSameAs(editor.Layers[1]);
        editor.Layers.Select(l => l.IsActive).ShouldBe([false, true]);
        editor.FileName.ShouldBe(Stacks.HardName);
        editor.Document.ShouldBeSameAs(editor.Layers[1].Document);
        editor.GetShownValue("Enemy.Speed").ShouldBe("150");
        editor.GetShownValue("Enemy.Run").ShouldBe("150");
        editor.GetShownValue("Enemy.Hp").ShouldBe("10");
        editor.GetShownValue("Enemy.Rage").ShouldBe("10");
        editor.IsDirty.ShouldBeFalse();
    }

    [Fact]
    public async Task Adding_a_layer_raises_the_changed_properties_rebuilds_once_and_keeps_the_selection()
    {
        var editor = new EditorViewModel(Stacks.Files());
        await editor.OpenAsync(TestContext.Current.CancellationToken);
        editor.Select("Enemy.Hp");
        var changed = new List<string?>();
        editor.PropertyChanged += (_, e) => changed.Add(e.PropertyName);

        await editor.AddLayerAsync(TestContext.Current.CancellationToken);

        changed.ShouldContain(nameof(EditorViewModel.Layers));
        changed.ShouldContain(nameof(EditorViewModel.IsStack));
        changed.ShouldContain(nameof(EditorViewModel.ActiveLayer));
        changed.ShouldContain(nameof(EditorViewModel.Document));
        changed.ShouldContain(nameof(EditorViewModel.FileName));
        changed.Count(name => name == nameof(EditorViewModel.Roots)).ShouldBe(1);
        editor.SelectedNode.ShouldNotBeNull().Path.ShouldBe("Enemy.Hp");
    }

    [Fact]
    public async Task A_cancelled_pick_adds_nothing()
    {
        var editor = new EditorViewModel(new FakeFileAccess().Returns(Stacks.BaseName, Stacks.Base).Cancels());
        await editor.OpenAsync(TestContext.Current.CancellationToken);

        (await editor.AddLayerAsync(TestContext.Current.CancellationToken)).ShouldBeFalse();

        editor.Layers.Count.ShouldBe(1);
        editor.LayerMessage.ShouldBeNull();
    }

    [Fact]
    public async Task A_file_already_open_in_the_stack_is_refused_with_a_message()
    {
        var files = new FakeFileAccess().Returns(Stacks.BaseName, Stacks.Base, "base").Returns(Stacks.BaseName, Stacks.Base, "base").Cancels();
        var editor = new EditorViewModel(files);
        await editor.OpenAsync(TestContext.Current.CancellationToken);

        (await editor.AddLayerAsync(TestContext.Current.CancellationToken)).ShouldBeFalse();

        editor.Layers.Count.ShouldBe(1);
        editor.LayerMessage.ShouldNotBeNull().ShouldContain(Stacks.BaseName, Case.Sensitive);

        (await editor.AddLayerAsync(TestContext.Current.CancellationToken)).ShouldBeFalse();
        editor.LayerMessage.ShouldBeNull();
    }

    [Fact]
    public async Task Files_the_head_cannot_identify_are_added_even_under_the_same_name()
    {
        var editor = new EditorViewModel(new FakeFileAccess().Returns("a.tokens.json", Stacks.Base).Returns("a.tokens.json", Stacks.Hard));
        await editor.OpenAsync(TestContext.Current.CancellationToken);

        (await editor.AddLayerAsync(TestContext.Current.CancellationToken)).ShouldBeTrue();

        editor.Layers.Count.ShouldBe(2);
    }

    [Fact]
    public async Task Adding_a_layer_with_no_file_open_opens_it_as_the_base()
    {
        var editor = new EditorViewModel(Stacks.Files());

        (await editor.AddLayerAsync(TestContext.Current.CancellationToken)).ShouldBeTrue();

        editor.Layers.ShouldHaveSingleItem().FileName.ShouldBe(Stacks.BaseName);
    }

    [Fact]
    public async Task A_layer_command_while_another_file_command_runs_does_nothing()
    {
        var files = Stacks.Files();
        var editor = await Stacks.OpenAsync(files);
        files.Returns("other.tokens.json", Other);
        files.OpenGate = new TaskCompletionSource();

        var adding = editor.AddLayerAsync(TestContext.Current.CancellationToken);
        (await editor.AddLayerAsync(TestContext.Current.CancellationToken)).ShouldBeFalse();
        (await editor.RemoveLayerAsync(editor.Layers[0], TestContext.Current.CancellationToken)).ShouldBeFalse();
        (await editor.OpenAsync(TestContext.Current.CancellationToken)).ShouldBeFalse();
        files.OpenGate.SetResult();

        (await adding).ShouldBeTrue();
        editor.Layers.Count.ShouldBe(3);
    }

    [Fact]
    public async Task Moving_a_layer_changes_the_winning_value_and_no_bytes()
    {
        var editor = await Stacks.OpenAsync();
        var (bottom, top) = (editor.Layers[0], editor.Layers[1]);
        editor.Select("Enemy.Speed");

        editor.MoveLayer(top, 0);

        editor.Layers.ShouldBe([top, bottom]);
        editor.GetShownValue("Enemy.Speed").ShouldBe("120");
        editor.ActiveLayer.ShouldBeSameAs(top);
        editor.SelectedNode.ShouldNotBeNull().Path.ShouldBe("Enemy.Speed");
        editor.Details.ShouldNotBeNull().Layer.ShouldBeSameAs(bottom);
        bottom.Text().ShouldBe(Stacks.Base);
        top.Text().ShouldBe(Stacks.Hard);
        editor.IsDirty.ShouldBeFalse();
    }

    [Fact]
    public async Task Moving_a_layer_out_of_the_stack_or_naming_one_that_is_not_in_it_throws()
    {
        var editor = await Stacks.OpenAsync();
        var stranger = (await Stacks.OpenAsync()).Layers[0];

        Should.Throw<ArgumentOutOfRangeException>(() => editor.MoveLayer(editor.Layers[0], 2));
        Should.Throw<ArgumentException>(() => editor.MoveLayer(stranger, 0));
        Should.Throw<ArgumentException>(() => editor.ActiveLayer = stranger);
        Should.Throw<ArgumentException>(() => editor.FilterLayer = stranger);
    }

    [Fact]
    public async Task Removing_a_layer_shows_what_the_rest_define_and_activates_the_layer_below()
    {
        var editor = await Stacks.OpenAsync();
        editor.Select("Enemy.Rage");

        (await editor.RemoveLayerAsync(editor.Layers[1], TestContext.Current.CancellationToken)).ShouldBeTrue();

        editor.Layers.ShouldHaveSingleItem().FileName.ShouldBe(Stacks.BaseName);
        editor.ActiveLayer.ShouldBeSameAs(editor.Layers[0]);
        editor.Layers[0].IsActive.ShouldBeTrue();
        editor.FileName.ShouldBe(Stacks.BaseName);
        editor.GetShownValue("Enemy.Speed").ShouldBe("120");
        editor.SelectedNode.ShouldNotBeNull().Path.ShouldBe("Enemy");
    }

    [Fact]
    public async Task Removing_a_layer_that_is_not_active_keeps_the_active_one()
    {
        var editor = await Stacks.OpenAsync();
        var top = editor.Layers[1];

        (await editor.RemoveLayerAsync(editor.Layers[0], TestContext.Current.CancellationToken)).ShouldBeTrue();

        editor.ActiveLayer.ShouldBeSameAs(top);
        editor.Layers.ShouldBe([top]);
    }

    [Fact]
    public async Task Removing_a_dirty_layer_asks_first_and_names_only_that_file()
    {
        var prompt = new FakePrompt(discard: false);
        var editor = await Stacks.OpenAsync(prompt: prompt);
        editor.Select("Enemy.Speed");
        editor.EditValue("160").ShouldBeTrue();
        editor.Select("Enemy.Hp");
        editor.EditValue("11").ShouldBeTrue();

        (await editor.RemoveLayerAsync(editor.Layers[1], TestContext.Current.CancellationToken)).ShouldBeFalse();
        prompt.Asked.ShouldBe([Stacks.HardName]);
        editor.Layers.Count.ShouldBe(2);

        prompt.Discard = true;
        (await editor.RemoveLayerAsync(editor.Layers[1], TestContext.Current.CancellationToken)).ShouldBeTrue();
        editor.Layers.ShouldHaveSingleItem().IsDirty.ShouldBeTrue();
        editor.GetShownValue("Enemy.Hp").ShouldBe("11");
    }

    [Fact]
    public async Task Removing_a_clean_layer_asks_nothing_even_when_another_is_dirty()
    {
        var prompt = new FakePrompt(discard: false);
        var editor = await Stacks.OpenAsync(prompt: prompt);
        editor.Select("Enemy.Hp");
        editor.EditValue("11").ShouldBeTrue();

        (await editor.RemoveLayerAsync(editor.Layers[1], TestContext.Current.CancellationToken)).ShouldBeTrue();

        prompt.Asked.ShouldBeEmpty();
    }

    [Fact]
    public async Task The_last_layer_is_closed_not_removed()
    {
        var editor = await Editors.OpenAsync(Stacks.Base);

        await Should.ThrowAsync<InvalidOperationException>(() => editor.RemoveLayerAsync(editor.Layers[0], TestContext.Current.CancellationToken));

        editor.Layers.Count.ShouldBe(1);
    }

    [Theory]
    [InlineData("open")]
    [InlineData("new")]
    [InlineData("close")]
    public async Task Open_New_and_Close_replace_the_whole_stack_and_ask_about_a_dirty_lower_layer(string command)
    {
        var files = Stacks.Files().Returns("other.tokens.json", Other);
        var prompt = new FakePrompt(discard: false);
        var editor = await Stacks.OpenAsync(files, prompt);
        editor.Select("Enemy.Hp");
        editor.EditValue("11").ShouldBeTrue();
        editor.Layers.Select(l => l.IsDirty).ShouldBe([true, false]);

        (await Run()).ShouldBeFalse();
        prompt.Asked.ShouldBe([Stacks.BaseName]);
        editor.Layers.Count.ShouldBe(2);

        prompt.Discard = true;
        (await Run()).ShouldBeTrue();
        editor.Layers.Count.ShouldBe(command == "close" ? 0 : 1);
        editor.IsDirty.ShouldBeFalse();

        Task<bool> Run() => command switch
        {
            "open" => editor.OpenAsync(TestContext.Current.CancellationToken),
            "new" => editor.NewAsync(TestContext.Current.CancellationToken),
            _ => editor.CloseAsync(TestContext.Current.CancellationToken),
        };
    }

    [Fact]
    public async Task The_prompt_names_every_dirty_file()
    {
        var prompt = new FakePrompt(discard: false);
        var editor = await Stacks.OpenAsync(prompt: prompt);
        editor.Select("Enemy.Hp");
        editor.EditValue("11");
        editor.Select("Enemy.Speed");
        editor.EditValue("160");

        await editor.CloseAsync(TestContext.Current.CancellationToken);

        prompt.Asked.ShouldBe([Stacks.BaseName + ", " + Stacks.HardName]);
    }

    [Fact]
    public async Task The_selected_token_shows_its_layer_and_the_values_it_overrides_nearest_first()
    {
        const string Boss = """{ "Enemy": { "Speed": { "$value": "{Enemy.Hp}" } } }""";
        var editor = await Stacks.OpenAsync(Stacks.Files().Returns("boss.tokens.json", Boss));
        await editor.AddLayerAsync(TestContext.Current.CancellationToken);

        editor.Select("Enemy.Speed");

        var details = editor.Details.ShouldNotBeNull();
        details.Layer.ShouldBeSameAs(editor.Layers[2]);
        details.Overridden.Select(o => (o.Layer.FileName, o.ValueJson)).ShouldBe([(Stacks.HardName, "150"), (Stacks.BaseName, "120.0")]);
        editor.Select("Enemy.Hp");
        editor.Details.ShouldNotBeNull().Layer.ShouldBeSameAs(editor.Layers[0]);
        editor.Details.ShouldNotBeNull().Overridden.ShouldBeEmpty();
    }

    [Fact]
    public async Task An_overridden_reference_shows_what_the_file_writes_and_a_group_shows_no_layer()
    {
        var editor = await Stacks.OpenAsync(new FakeFileAccess()
            .Returns("a.tokens.json", """{ "n": { "$type": "number", "a": { "$value": 1 }, "b": { "$value": "{n.a}" }, "c": { "$ref": "#/n/a" } } }""")
            .Returns("b.tokens.json", """{ "n": { "b": { "$value": 2 }, "c": { "$value": 3 } } }"""));

        editor.Select("n.b");
        editor.Details.ShouldNotBeNull().Overridden.ShouldHaveSingleItem().ValueJson.ShouldBe("\"{n.a}\"");
        editor.Select("n.c");
        editor.Details.ShouldNotBeNull().Overridden.ShouldHaveSingleItem().ValueJson.ShouldBe("\"#/n/a\"");
        editor.Select("n");
        editor.Details.ShouldNotBeNull().Layer.ShouldBeNull();
        editor.Details.ShouldNotBeNull().Overridden.ShouldBeEmpty();
    }

    [Fact]
    public async Task With_one_file_open_the_details_name_no_layer()
    {
        var editor = await Editors.OpenAsync(Stacks.Base);

        editor.Select("Enemy.Speed");

        editor.Details.ShouldNotBeNull().Layer.ShouldBeNull();
        editor.Details.ShouldNotBeNull().Overridden.ShouldBeEmpty();
    }

    [Fact]
    public async Task The_layer_filter_shows_only_tokens_that_layer_defines_and_follows_the_layer_when_it_moves()
    {
        var editor = await Stacks.OpenAsync();

        editor.FilterLayer = editor.Layers[0];
        editor.IsFilterActive.ShouldBeTrue();
        editor.FilterMatches.Select(n => n.Path).ShouldBe(["Enemy.Hp", "Enemy.Run"]);
        editor.VisibleNodes.Select(n => n.Path).ShouldBe(["Enemy", "Enemy.Hp", "Enemy.Run"]);

        editor.FilterLayer = editor.Layers[1];
        editor.FilterMatches.Select(n => n.Path).ShouldBe(["Enemy.Speed", "Enemy.Rage"]);

        editor.MoveLayer(editor.Layers[1], 0);
        editor.FilterMatches.Select(n => n.Path).ShouldBe(["Enemy.Rage"]);

        editor.ClearFilter();
        editor.FilterLayer.ShouldBeNull();
        editor.IsFilterActive.ShouldBeFalse();
    }

    [Fact]
    public async Task The_layer_filter_goes_with_its_layer_and_with_the_stack()
    {
        var editor = await Stacks.OpenAsync(Stacks.Files().Returns("other.tokens.json", Other));
        await editor.AddLayerAsync(TestContext.Current.CancellationToken);

        editor.FilterLayer = editor.Layers[2];
        await editor.RemoveLayerAsync(editor.Layers[2], TestContext.Current.CancellationToken);
        editor.FilterLayer.ShouldBeNull();

        editor.FilterLayer = editor.Layers[0];
        await editor.RemoveLayerAsync(editor.Layers[1], TestContext.Current.CancellationToken);
        editor.FilterLayer.ShouldBeNull();
        editor.IsFilterActive.ShouldBeFalse();
    }

    [Fact]
    public async Task A_problem_belongs_to_the_document_of_the_layer_it_is_in()
    {
        var editor = await Stacks.OpenAsync(new FakeFileAccess()
            .Returns(Stacks.BaseName, Stacks.Base)
            .Returns("broken.tokens.json", """{ "Enemy": { "Bad": { "$value": "{Enemy.Missing}" } } }"""));

        editor.Errors.ShouldHaveSingleItem().Document.ShouldBeSameAs(editor.Layers[1].Document);
    }
}
