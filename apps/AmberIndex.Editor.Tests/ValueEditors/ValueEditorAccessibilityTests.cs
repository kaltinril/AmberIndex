using System.Linq;
using System.Threading.Tasks;
using AmberIndex.Editor.Tests.Support;
using AmberIndex.Editor.ValueEditors;
using Avalonia.Automation.Peers;
using Avalonia.Controls;
using Avalonia.Controls.Primitives;
using Avalonia.VisualTree;
using Shouldly;
using Xunit;

namespace AmberIndex.Editor.Tests.ValueEditors;

/// <summary>Every interactive part of every editor has a name for screen readers and a tooltip or visible text.</summary>
public sealed class ValueEditorAccessibilityTests
{
    [Theory]
    [MemberData(nameof(ValueEditorRoundTripTests.Paths), MemberType = typeof(ValueEditorRoundTripTests))]
    public Task Every_interactive_part_is_named(string path) => Headless.Run(() =>
    {
        var editor = ValueEditorFactory.Create(ValueEditorRoundTripTests.TypeOf(path), Samples.Get(path)).ShouldNotBeNull();
        EditorHost.Show(editor);

        // Our own parts; a control template's (a combo box's inner parts, a scroll bar's arrows) are the theme's.
        var parts = editor.GetVisualDescendants().OfType<Control>()
            .Where(c => c is Button or TextBox or ComboBox or ToggleButton && c.TemplatedParent is null && c.IsEffectivelyVisible)
            .ToList();

        parts.ShouldNotBeEmpty();
        foreach (var part in parts)
        {
            var label = part.Name ?? part.GetType().Name;
            ControlAutomationPeer.CreatePeerForElement(part).GetName().ShouldNotBeNullOrWhiteSpace(label);
            (ToolTip.GetTip(part) is not null || part is CheckBox { Content: string }).ShouldBeTrue(label);
        }
    });
}
