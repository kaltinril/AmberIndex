namespace AmberIndex.Editor.Core;

/// <summary>Which value editor the selected node takes.</summary>
public enum ValueEditKind
{
    /// <summary>No value to edit: nothing is selected, or a group is.</summary>
    None,

    /// <summary>A <c>number</c> token: a field that takes only a number.</summary>
    Number,

    /// <summary>Any other token: its value as one JSON value, until the library resolves more types.</summary>
    RawJson,
}
