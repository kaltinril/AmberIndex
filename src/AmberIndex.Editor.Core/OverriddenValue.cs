namespace AmberIndex.Editor.Core;

/// <summary>A value the selected token hides: what a layer below the one that defines it writes at the same path (<see cref="TokenDetails.Overridden"/>).</summary>
public sealed class OverriddenValue
{
    internal OverriddenValue(EditorLayer layer, string valueJson)
    {
        Layer = layer;
        ValueJson = valueJson;
    }

    /// <summary>Gets the layer that writes the hidden value.</summary>
    public EditorLayer Layer { get; }

    /// <summary>Gets the value as that layer's file writes it, an alias included: its <c>$value</c>, or the pointer of a <c>$ref</c> token.</summary>
    public string ValueJson { get; }
}
