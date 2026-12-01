using System.Linq;
using System.Threading.Tasks;
using AmberIndex.Editor.Core.Tests.Support;
using Shouldly;
using Xunit;

namespace AmberIndex.Editor.Core.Tests;

/// <summary>F04.4 (T04.4.5): the errors pane lists the token set's errors, and choosing one selects its token.</summary>
public sealed class ErrorsPaneTests
{
    private const string WithProblems = """
        {
          "Enemy": {
            "Speed": { "$type": "number", "$value": "{Enemy.Missing}" },
            "Size": { "$type": "number", "$value": 2, "comment": "tuned" }
          },
          "accent": {
            "$root": { "$type": "number" },
            "light": { "$type": "number", "$value": 1 }
          }
        }
        """;

    [Fact]
    public async Task The_errors_pane_lists_resolution_problems_as_well_as_load_problems()
    {
        var editor = await Editors.OpenAsync(WithProblems);

        editor.Errors.Select(e => (e.Kind, e.Path)).ShouldBe(
            [
                (TokenErrorKind.MissingAliasTarget, "Enemy.Speed"),
                (TokenErrorKind.InvalidMember, "Enemy.Size"),
                (TokenErrorKind.InvalidRootToken, "accent.$root"),
            ],
            ignoreOrder: true);
    }

    [Fact]
    public async Task Jumping_to_an_error_selects_its_token_and_expands_the_groups_above_it()
    {
        var editor = await Editors.OpenAsync(WithProblems);
        var error = editor.Errors.Single(e => e.Kind == TokenErrorKind.MissingAliasTarget);

        editor.JumpTo(error).ShouldBeTrue();

        editor.SelectedNode.ShouldNotBeNull().Path.ShouldBe("Enemy.Speed");
        editor.VisibleNodes.ShouldContain(editor.SelectedNode);
    }

    [Fact]
    public async Task Jumping_to_an_invalid_root_token_selects_its_group()
    {
        var editor = await Editors.OpenAsync(WithProblems);
        var error = editor.Errors.Single(e => e.Kind == TokenErrorKind.InvalidRootToken);

        editor.JumpTo(error).ShouldBeTrue();

        editor.SelectedNode.ShouldNotBeNull().Path.ShouldBe("accent");
        editor.Details.ShouldNotBeNull().Errors.ShouldHaveSingleItem().ShouldBeSameAs(error);
    }

    [Fact]
    public async Task Jumping_to_an_error_with_no_path_selects_nothing()
    {
        var editor = await Editors.OpenAsync("{ \"a\": { \"$type\": \"number\", \"$value\": 1 },");
        var error = editor.Errors.ShouldHaveSingleItem();
        error.Path.ShouldBeNull();

        editor.JumpTo(error).ShouldBeFalse();

        editor.SelectedNode.ShouldBeNull();
    }

    [Fact]
    public async Task Jumping_to_an_error_of_the_root_group_selects_nothing()
    {
        var editor = await Editors.OpenAsync("""{ "$value": 1, "a": { "$type": "number", "$value": 1 } }""");
        var error = editor.Errors.ShouldHaveSingleItem();
        error.Path.ShouldBe(string.Empty);

        editor.JumpTo(error).ShouldBeFalse();

        editor.SelectedNode.ShouldBeNull();
    }
}
