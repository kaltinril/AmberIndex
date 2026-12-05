namespace AmberIndex.Editor;

using System;
using AmberIndex.Editor.Core;

/// <summary>Tells a host when the open file gains or loses unsaved changes (the browser head arms its leave-page prompt).</summary>
internal static class UnsavedChanges
{
    /// <summary>Calls <paramref name="report"/> with <see cref="EditorViewModel.IsDirty"/> each time it changes.</summary>
    public static void Observe(EditorViewModel editor, Action<bool> report)
    {
        ArgumentNullException.ThrowIfNull(editor);
        ArgumentNullException.ThrowIfNull(report);
        editor.PropertyChanged += (_, e) =>
        {
            if (e.PropertyName == nameof(EditorViewModel.IsDirty))
            {
                report(editor.IsDirty);
            }
        };
    }
}
