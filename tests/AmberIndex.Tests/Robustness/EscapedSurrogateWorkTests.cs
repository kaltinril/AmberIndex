using System;
using System.Globalization;
using System.Runtime.ExceptionServices;
using System.Text;
using AmberIndex.Resolving;
using Shouldly;
using Xunit;

namespace AmberIndex.Tests.Robustness;

/// <summary>
/// T13.2.3: an escaped unpaired surrogate (<c>"\ud800"</c>) is valid JSON with no text. Learning that from the exception
/// <c>Utf8JsonReader.GetString()</c> throws costs one caught exception per string, about 8 s per million names, so the
/// library finds it by scanning the escaped bytes instead. The test counts exceptions thrown on its thread (a count, not
/// wall time) while a file full of such strings is loaded, resolved and read through a token set, in every position the
/// library decodes a string: names, <c>$type</c>, <c>$description</c>, <c>$deprecated</c>, alias and pointer text,
/// <c>$extends</c>, strings and member names inside composite and single values, the reference walk of a rename, and the comparison of
/// old and new values for the <c>Changed</c> event of a reload.
/// </summary>
public sealed class EscapedSurrogateWorkTests
{
    private const int Count = 300;

    [ThreadStatic]
    private static bool counting;

    [ThreadStatic]
    private static int thrown;

    [Fact]
    public void Escaped_unpaired_surrogates_are_found_without_one_exception_each()
    {
        var text = Document();

        var exceptions = CountExceptions(() =>
        {
            foreach (var strict in new[] { false, true })
            {
                var document = TokenDocument.Load(text, new TokenLoadOptions { Strict = strict });
                document.Root.ShouldNotBeNull();
                TokenResolver.Resolve(document);
                var set = new TokenSet();
                set.AddLayer(document);
                set.GetTokens().Count.ShouldBeGreaterThan(Count);
                foreach (var info in set.GetTokens())
                {
                    set.TryGetRaw(info.Path, out _);
                }

                // A rename reads every value for the references it rewrites.
                set.Rename("c", "c2").Applied.ShouldBeTrue();

                // A reload whose every value is spaced differently compares each value as JSON for the Changed event.
                var changes = 0;
                set.Changed += e => changes += e.Changes.Count;
                set.Reload(0, new StringBuilder(text).Replace("\": ", "\":  ").ToString());
                changes.ShouldBeGreaterThan(0);
            }
        });

        exceptions.ShouldBe(0, $"exceptions thrown while reading {Count} of each escaped-surrogate shape");
    }

    // Every shape repeated Count times, each name made unique by its number.
    private static string Document()
    {
        var json = new StringBuilder("{\"c\": {\"$type\": \"color\", \"$value\": {\"colorSpace\": \"srgb\", \"components\": [1, 0, 0]}}");
        for (var i = 0; i < Count; i++)
        {
            var n = i.ToString(CultureInfo.InvariantCulture);
            json.Append(", \"name\\ud800").Append(n).Append("\": {\"$type\": \"number\", \"$value\": 1}")
                .Append(", \"t").Append(n).Append("\": {\"$type\": \"\\udc00\", \"$value\": \"\\ud800\", \"$description\": \"\\ud800\", \"$deprecated\": \"\\udc00\"}")
                .Append(", \"a").Append(n).Append("\": {\"$type\": \"number\", \"$value\": \"{\\ud800.").Append(n).Append("}\"}")
                .Append(", \"r").Append(n).Append("\": {\"$type\": \"number\", \"$ref\": \"#/\\ud800").Append(n).Append("\"}")
                .Append(", \"v").Append(n).Append("\": {\"$type\": \"number\", \"$value\": {\"$ref\": \"#/\\udc00").Append(n).Append("/$value\"}}")
                .Append(", \"e").Append(n).Append("\": {\"$extends\": \"{\\ud800").Append(n).Append("}\"}")
                .Append(", \"b").Append(n).Append("\": {\"$type\": \"border\", \"$value\": {\"color\": \"{c}\", \"width\": {\"value\": 1, \"unit\": \"\\ud800\"}, \"style\": \"\\udc00\"}}")
                .Append(", \"f").Append(n).Append("\": {\"$type\": \"fontFamily\", \"$value\": [\"\\ud800\", \"Arial\"]}")
                .Append(", \"d").Append(n).Append("\": {\"$type\": \"dimension\", \"$value\": {\"value\": 1, \"unit\": \"\\udc00\"}}")
                .Append(", \"m").Append(n).Append("\": {\"$type\": \"duration\", \"$value\": {\"\\ud800\": 1, \"value\": 1, \"unit\": \"ms\"}}")
                .Append(", \"o").Append(n).Append("\": {\"$type\": \"number\", \"$value\": {\"\\udc00\": 1}}")
                .Append(", \"n").Append(n).Append("\": {\"$type\": \"shadow\", \"$value\": {\"color\": \"{c}\", \"offsetX\": {\"\\ud800\": 1}}}")
                .Append(", \"s").Append(n).Append("\": {\"$type\": \"dimension\", \"$value\": {\"value\": {\"$ref\": \"#/c/$value/components/0\"}, \"unit\": \"\\ud800\", \"\\udc00\": 1}}")
                .Append(", \"u").Append(n).Append("\": {\"$type\": \"dimension\", \"$value\": {\"value\": {\"$ref\": \"#/c/$value/components/0\"}, \"unit\": \"px\"}}")
                .Append(", \"w").Append(n).Append("\": {\"$type\": \"border\", \"$value\": {\"color\": \"{c}\", \"width\": {\"$ref\": \"#/b").Append(n).Append("/$value/width\"}, \"style\": \"solid\"}}");
        }

        return json.Append('}').ToString();
    }

    private static int CountExceptions(Action action)
    {
        void OnThrow(object? sender, FirstChanceExceptionEventArgs e)
        {
            if (counting)
            {
                thrown++;
            }
        }

        AppDomain.CurrentDomain.FirstChanceException += OnThrow;
        try
        {
            thrown = 0;
            counting = true;
            action();
            return thrown;
        }
        finally
        {
            counting = false;
            AppDomain.CurrentDomain.FirstChanceException -= OnThrow;
        }
    }
}
