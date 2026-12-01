using System;
using System.Collections;
using System.Collections.Generic;
using System.Globalization;
using System.Linq;
using System.Reflection;
using System.Text;
using AmberIndex.Mapping;
using Shouldly;

namespace AmberIndex.Reflection.Tests.Support;

/// <summary>Compares what the generated route and the reflection route produced: mapping results field by field, objects by their public state.</summary>
internal static class Same
{
    /// <summary>Asserts that two mapping results report the same members, tokens and problems, in the same order.</summary>
    public static void Result(TokenMappingResult reflected, TokenMappingResult generated)
    {
        reflected.Succeeded.ShouldBe(generated.Succeeded);
        reflected.AppliedMembers.ShouldBe(generated.AppliedMembers);
        reflected.UnmatchedMembers.ShouldBe(generated.UnmatchedMembers);
        reflected.UnmatchedTokens.ShouldBe(generated.UnmatchedTokens);
        reflected.Errors.Select(Describe).ShouldBe(generated.Errors.Select(Describe));
    }

    /// <summary>Asserts that two objects hold the same public state, read recursively.</summary>
    public static void State(object? reflected, object? generated) => Text(reflected).ShouldBe(Text(generated));

    /// <summary>The public state of an object as text: fields and readable properties by name, dictionaries by key.</summary>
    public static string Text(object? value)
    {
        var text = new StringBuilder();
        Write(text, value, 0);
        return text.ToString();
    }

    private static string Describe(TokenMappingError error) => error.Kind + "|" + error.Path + "|" + error.Member + "|" + error.Message;

    private static void Write(StringBuilder text, object? value, int depth)
    {
        if (depth > 16)
        {
            throw new InvalidOperationException("The object is nested deeper than a test model.");
        }

        switch (value)
        {
            case null:
                text.Append("null");
                return;
            case string or char or bool or Enum or TimeSpan:
                text.Append(Convert.ToString(value, CultureInfo.InvariantCulture));
                return;
            case double d:
                text.Append(d.ToString("R", CultureInfo.InvariantCulture));
                return;
            case float f:
                text.Append(f.ToString("R", CultureInfo.InvariantCulture));
                return;
            case IFormattable formattable when value.GetType().IsPrimitive || value is decimal:
                text.Append(formattable.ToString(null, CultureInfo.InvariantCulture));
                return;
            case IDictionary dictionary:
                text.Append('{');
                foreach (var key in dictionary.Keys.Cast<object>().OrderBy(k => (string)k, StringComparer.Ordinal))
                {
                    text.Append((string)key).Append('=');
                    Write(text, dictionary[key], depth + 1);
                    text.Append(';');
                }

                text.Append('}');
                return;
        }

        var type = value.GetType();
        if (type.Namespace == "AmberIndex")
        {
            text.Append(value);
            return;
        }

        text.Append('(');
        var members = new List<(string Name, object? Value)>();
        foreach (var field in type.GetFields(BindingFlags.Public | BindingFlags.Instance))
        {
            members.Add((field.Name, field.GetValue(value)));
        }

        foreach (var property in type.GetProperties(BindingFlags.Public | BindingFlags.Instance))
        {
            if (property.GetIndexParameters().Length == 0 && property.GetGetMethod() is not null)
            {
                members.Add((property.Name, property.GetValue(value)));
            }
        }

        foreach (var (name, member) in members.OrderBy(m => m.Name, StringComparer.Ordinal))
        {
            text.Append(name).Append('=');
            Write(text, member, depth + 1);
            text.Append(';');
        }

        text.Append(')');
    }
}
