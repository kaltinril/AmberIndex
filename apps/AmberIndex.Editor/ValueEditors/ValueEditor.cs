namespace AmberIndex.Editor.ValueEditors;

using System;
using System.Collections.Generic;
using Avalonia;
using Avalonia.Controls;
using Avalonia.Layout;

/// <summary>A typed value an editor committed or previews.</summary>
public sealed class ValueEditorEventArgs(object value) : EventArgs
{
    /// <summary>Gets the typed value: a <see cref="double"/> for <c>number</c>, otherwise the library's struct (<see cref="TokenColor"/>, <see cref="TokenBorder"/>, ...).</summary>
    public object Value { get; } = value;
}

/// <summary>
/// A form editor for one official DTCG type, so a token's value is edited without reading or writing JSON. Create one
/// with <see cref="ValueEditorFactory.Create(string?, object?, string?)"/>.
/// </summary>
/// <remarks>
/// <para>
/// <see cref="ValueCommitted"/> is raised once per change the user makes (Enter, focus loss, a step, the end of a
/// drag, a picker closing, a list edit), with the whole new typed value, and never when the value is unchanged, so a
/// no-op never dirties the file. <see cref="ValuePreview"/> may be raised while a drag or a picker moves; it is for
/// live previews only and is always followed by one commit or none.
/// </para>
/// <para>
/// Setting <see cref="Value"/> shows another value at any time (after an edit was applied or undone) without raising
/// anything, and leaves what the user is typing alone when the value is the one already shown.
/// </para>
/// </remarks>
public abstract class ValueEditor : UserControl
{
    private readonly List<NumberField> fields = [];
    private readonly List<ValueEditor> children = [];
    private readonly ContentControl body;
    private readonly TextBlock validationText;
    private string? ownProblem;
    private bool showsValidationMessage = true;

    private protected ValueEditor()
    {
        Classes.Add("ve-editor");
        body = new ContentControl { HorizontalContentAlignment = HorizontalAlignment.Stretch };
        validationText = new TextBlock { Name = "ValidationText", Classes = { "ve-message" }, IsVisible = false };
        var panel = new StackPanel { Spacing = 6 };
        panel.Children.Add(body);
        panel.Children.Add(validationText);
        Content = panel;
    }

    /// <summary>Raised with the new typed value when the user commits a change.</summary>
    public event EventHandler<ValueEditorEventArgs>? ValueCommitted;

    /// <summary>Raised with a provisional typed value while a drag or an open picker changes it.</summary>
    public event EventHandler<ValueEditorEventArgs>? ValuePreview;

    /// <summary>Raised when <see cref="IsValid"/> or <see cref="ValidationMessage"/> changes.</summary>
    public event EventHandler? ValidationChanged;

    /// <summary>Gets the DTCG <c>$type</c> this editor edits, such as <c>color</c>.</summary>
    public abstract string TokenType { get; }

    /// <summary>
    /// Gets or sets the current typed value (a <see cref="double"/> for <c>number</c>, otherwise the library's struct
    /// for the type). Setting it shows the value and raises no event.
    /// </summary>
    /// <exception cref="ArgumentException">The value set is not of this editor's type.</exception>
    public abstract object Value { get; set; }

    /// <summary>Gets whether everything typed is acceptable; while it is not, nothing is committed.</summary>
    public bool IsValid => ValidationMessage is null;

    /// <summary>Gets why the typed input is refused, or null.</summary>
    public string? ValidationMessage { get; private set; }

    /// <summary>Gets or sets whether the editor shows <see cref="ValidationMessage"/> under itself; an editor nested in another leaves it to the outer one.</summary>
    public bool ShowsValidationMessage
    {
        get => showsValidationMessage;
        set
        {
            showsValidationMessage = value;
            UpdateValidation();
        }
    }

    /// <summary>
    /// Gets or sets the widest the form grows: it fills the width it is given up to this, at the left, and shrinks in a
    /// narrower pane. Each editor sets a width that suits it; <see cref="double.PositiveInfinity"/> always fills.
    /// </summary>
    public double FormMaxWidth
    {
        get;
        set
        {
            field = value;
            InvalidateMeasure();
        }
    } = double.PositiveInfinity;

    /// <summary>Sets the editor's form, above the validation message.</summary>
    private protected Control Body
    {
        set => body.Content = value;
    }

    /// <summary>Raises <see cref="ValueCommitted"/>.</summary>
    private protected void RaiseCommitted(object value) => ValueCommitted?.Invoke(this, new ValueEditorEventArgs(value));

    /// <summary>Raises <see cref="ValuePreview"/>.</summary>
    private protected void RaisePreview(object value) => ValuePreview?.Invoke(this, new ValueEditorEventArgs(value));

    /// <summary>Includes a number field's validation in the editor's.</summary>
    private protected NumberField Track(NumberField field)
    {
        fields.Add(field);
        field.ValidationChanged += (_, _) => UpdateValidation();
        return field;
    }

    /// <summary>Includes a nested editor's validation in this one's, hides its own message and lets it fill its cell.</summary>
    private protected T Track<T>(T child)
        where T : ValueEditor
    {
        children.Add(child);
        child.ShowsValidationMessage = false;
        child.FormMaxWidth = double.PositiveInfinity;
        child.ValidationChanged += (_, _) => UpdateValidation();
        return child;
    }

    /// <summary>Stops including a nested editor that left the form.</summary>
    private protected void Untrack(ValueEditor child)
    {
        children.Remove(child);
        UpdateValidation();
    }

    /// <summary>Sets or clears a problem of the editor's own (not one of its fields).</summary>
    private protected void SetProblem(string? message)
    {
        ownProblem = message;
        UpdateValidation();
    }

    /// <inheritdoc/>
    protected override Size MeasureOverride(Size availableSize)
    {
        var desired = base.MeasureOverride(availableSize.WithWidth(Math.Min(availableSize.Width, FormMaxWidth)));
        return double.IsFinite(availableSize.Width) ? desired.WithWidth(Math.Min(availableSize.Width, FormMaxWidth)) : desired;
    }

    /// <inheritdoc/>
    protected override Size ArrangeOverride(Size finalSize)
    {
        base.ArrangeOverride(finalSize.WithWidth(Math.Min(finalSize.Width, FormMaxWidth)));
        return finalSize;
    }

    private void UpdateValidation()
    {
        var message = ownProblem;
        foreach (var field in fields)
        {
            if (message is null && !field.IsValid)
            {
                var name = field.AccessibleName ?? field.Label;
                message = string.IsNullOrEmpty(name) ? field.ValidationMessage : name + ": " + field.ValidationMessage;
            }
        }

        foreach (var child in children)
        {
            message ??= child.ValidationMessage;
        }

        validationText.Text = message;
        validationText.IsVisible = message is not null && showsValidationMessage;
        if (message != ValidationMessage)
        {
            ValidationMessage = message;
            ValidationChanged?.Invoke(this, EventArgs.Empty);
        }
    }
}

/// <summary>A <see cref="ValueEditor"/> of one typed value <typeparamref name="T"/>, which commits only real changes.</summary>
/// <typeparam name="T">The library's type for the token type, or <see cref="double"/>.</typeparam>
public abstract class ValueEditor<T> : ValueEditor
    where T : struct, IEquatable<T>
{
    private T current;

    private protected ValueEditor(T value) => current = value;

    /// <summary>Gets the current typed value.</summary>
    public T TypedValue => current;

    /// <inheritdoc/>
    public override object Value
    {
        get => current;
        set
        {
            var typed = Convert(value);
            current = typed;
            SetProblem(null);
            Show(typed);
        }
    }

    /// <summary>Converts a value set through <see cref="Value"/>; throws <see cref="ArgumentException"/> for another type.</summary>
    private protected virtual T Convert(object value) =>
        value is T typed ? typed : throw new ArgumentException($"A {TokenType} editor takes a {typeof(T).Name}, not {value?.GetType().Name ?? "null"}.", nameof(value));

    /// <summary>Shows <paramref name="value"/> in the form without raising anything.</summary>
    private protected abstract void Show(T value);

    /// <summary>Commits <paramref name="next"/> when it differs from the current value; shows it either way.</summary>
    private protected void Commit(T next)
    {
        SetProblem(null);
        if (next.Equals(current))
        {
            Show(current);
            return;
        }

        current = next;
        Show(next);
        RaiseCommitted(next);
    }

    /// <summary>Builds and commits a value; a value the library refuses sets the message and commits nothing.</summary>
    private protected void TryCommit(Func<T> build)
    {
        if (TryBuild(build, out var next))
        {
            Commit(next);
        }
    }

    /// <summary>Builds and previews a value; a value the library refuses previews nothing.</summary>
    private protected void TryPreview(Func<T> build)
    {
        try
        {
            RaisePreview(build());
        }
        catch (ArgumentException)
        {
        }
    }

    private bool TryBuild(Func<T> build, out T value)
    {
        try
        {
            value = build();
            return true;
        }
        catch (ArgumentException e)
        {
            value = default;
            SetProblem(FirstSentence(e.Message));
            return false;
        }
    }

    // ArgumentException appends " (Parameter 'x')" to the message; the person needs only the reason.
    private static string FirstSentence(string message)
    {
        var parameter = message.IndexOf(" (Parameter", StringComparison.Ordinal);
        return parameter < 0 ? message : message[..parameter];
    }
}
