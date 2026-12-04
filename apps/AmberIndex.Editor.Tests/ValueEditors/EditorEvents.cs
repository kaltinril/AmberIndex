using System.Collections.Generic;
using AmberIndex.Editor.ValueEditors;

namespace AmberIndex.Editor.Tests.ValueEditors;

/// <summary>Records what a value editor raises.</summary>
internal sealed class EditorEvents
{
    public EditorEvents(ValueEditor editor)
    {
        editor.ValueCommitted += (_, e) => Commits.Add(e.Value);
        editor.ValuePreview += (_, e) => Previews.Add(e.Value);
    }

    public List<object> Commits { get; } = [];

    public List<object> Previews { get; } = [];
}
