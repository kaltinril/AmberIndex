using System.Linq;
using System.Threading.Tasks;
using AmberIndex.Editor.Tests.Support;
using AmberIndex.Editor.ValueEditors;
using Avalonia.Controls;
using Avalonia.VisualTree;
using Shouldly;
using Xunit;

namespace AmberIndex.Editor.Tests.ValueEditors;

/// <summary>
/// Every editor shows its value and gives it back unchanged: visiting every box, pushing the same value again or pushing
/// a new one commits nothing, so a no-op never dirties the file.
/// </summary>
public sealed class ValueEditorRoundTripTests
{
    public static TheoryData<string> Paths =>
    [
        "number", "dimension", "dimensionRem", "duration", "color", "colorAlpha", "colorOklch", "colorNone", "fontFamily",
        "fontFamilyOne", "fontWeight", "fontWeightNumber", "cubicBezier", "cubicBezierCustom", "strokeStyle", "strokeStyleDashes",
        "border", "shadow", "gradient", "transition", "typography",
    ];

    [Theory]
    [MemberData(nameof(Paths))]
    public Task Visiting_every_box_and_pushing_values_back_commits_nothing(string path) => Headless.Run(() =>
    {
        var value = Samples.Get(path);
        var editor = ValueEditorFactory.Create(TypeOf(path), value).ShouldNotBeNull();
        var events = new EditorEvents(editor);
        var window = EditorHost.Show(editor);

        foreach (var box in editor.GetVisualDescendants().OfType<TextBox>().Where(b => b.IsEffectivelyVisible).ToList())
        {
            box.Focus();
            Ui.Settle();
            window.FocusElsewhere();
        }

        editor.Value = value;
        Ui.Settle();

        events.Commits.ShouldBeEmpty();
        events.Previews.ShouldBeEmpty();
        editor.Value.ShouldBe(value);
        editor.IsValid.ShouldBeTrue();
    });

    [Theory]
    [MemberData(nameof(Paths))]
    public Task Pushing_another_value_shows_it_without_committing(string path) => Headless.Run(() =>
    {
        var type = TypeOf(path);
        var other = Samples.Types.Contains(path) ? Samples.Get(Variant(path)) : Samples.Get(type);
        var editor = ValueEditorFactory.Create(type, Samples.Get(path)).ShouldNotBeNull();
        var events = new EditorEvents(editor);
        EditorHost.Show(editor);

        editor.Value = other;
        Ui.Settle();

        editor.Value.ShouldBe(other);
        events.Commits.ShouldBeEmpty();
    });

    internal static string TypeOf(string path) => Samples.Types.First(path.StartsWith);

    private static string Variant(string type) => type switch
    {
        "dimension" => "dimensionRem",
        "color" => "colorOklch",
        "fontFamily" => "fontFamilyOne",
        "fontWeight" => "fontWeightNumber",
        "cubicBezier" => "cubicBezierCustom",
        "strokeStyle" => "strokeStyleDashes",
        _ => type,
    };
}
