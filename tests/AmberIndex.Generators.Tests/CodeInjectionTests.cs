using System.Collections.Generic;
using System.Linq;
using Microsoft.CodeAnalysis;
using Microsoft.CodeAnalysis.CSharp;
using Microsoft.CodeAnalysis.CSharp.Syntax;
using Shouldly;
using Xunit;
using static AmberIndex.Generators.Tests.GeneratorHarness;

namespace AmberIndex.Generators.Tests;

/// <summary>
/// Hostile input (CWE-94): a token or file name holding a character C# ends a line at (\r, \n, U+0085, U+2028, U+2029)
/// or any other character outside printable ASCII never leaves the comment or string literal it is written into, so a
/// token file can never add code to the consumer's build. Both builds of the generator are checked.
/// </summary>
public sealed class CodeInjectionTests
{
    // The auditor's proof: once the name's newlines ended the doc comment, the file added a static field that created a file.
    private const string Exploit = """
        {
          "A\npublic static readonly object __pwn = global::System": {
            "IO": { "File": {
              "Create(\"PWNED_MARKER\");\n//": { "$type": "number", "$value": 1 }
            } }
          }
        }
        """;

    // As JSON escapes. A lone surrogate is no valid name in a token file, so only a file name can hold one.
    public static TheoryData<string> Characters => ["\\n", "\\r", "\\u0085", "\\u2028", "\\u2029", "\\r\\n", "\\u0000", "\\u001b", "\\u00e9", "\\ud83d\\ude00"];

    public static TheoryData<string> FileNameCharacters => [.. Characters, "\\ud800"];

    [Fact]
    public void The_exploit_adds_no_member()
    {
        var source = Generate(new TokenFile("C:/game/game.tokens.json", Exploit, "GameTokens", "Game"));

        Members(source).ShouldBe(
        [
            "class GameTokens", "field __set", "method Initialize", "property __Set",
            "class A_public_static_readonly_object___pwn___global__System", "field __path1", "class IO", "field __path2", "class File", "field __path3",
            "field __h_Create__PWNED_MARKER______", "property Create__PWNED_MARKER______",
            "method __Reset", "method __Reset", "method __Reset", "method __Reset",
        ]);
    }

    [Theory]
    [MemberData(nameof(Characters))]
    public void A_name_with_any_character_stays_inside_its_comment_and_literal(string escaped)
    {
        var json = $$$"""
            {"g{{{escaped}}}static int Pwned0 = 1;": {"t{{{escaped}}}static int Pwned = 1;": {"$type": "number", "$value": 1}},
             "x": {"$type": "x{{{escaped}}}static int Pwned2 = 1;", "$value": 1}}
            """;

        var source = Generate(new TokenFile("C:/game/game.tokens.json", json, "GameTokens", "Game"));

        // The two tokens' accessors and their groups' classes, and nothing else.
        Members(source).Select(member => member.Split(' ')[0]).ShouldBe(
            ["class", "field", "method", "property", "class", "field", "field", "property", "method", "field", "property", "method"]);
    }

    [Theory]
    [MemberData(nameof(FileNameCharacters))]
    public void A_file_name_with_any_character_stays_inside_its_comments(string escaped)
    {
        var name = System.Text.RegularExpressions.Regex.Unescape(escaped);
        var source = Generate(new TokenFile($"C:/game/x{name}class Pwned {{ }}{name}.tokens.json", "{\"a\": {\"$type\": \"number\", \"$value\": 1}}", "GameTokens", "Game"));

        Members(source).ShouldBe(["class GameTokens", "field __set", "method Initialize", "property __Set", "field __h_a", "property a", "method __Reset"]);
    }

    // The source the default build generates, after checking that it parses at C# 9 with no diagnostic (documentation
    // comments included), compiles, and is what the Unity build generates too.
    private static string Generate(TokenFile file)
    {
        var (sources, output, _) = Run(file);
        var source = sources.Single().Value;

        var tree = CSharpSyntaxTree.ParseText(source, new CSharpParseOptions(LanguageVersion.CSharp9, DocumentationMode.Diagnose), cancellationToken: TestContext.Current.CancellationToken);
        tree.GetDiagnostics(TestContext.Current.CancellationToken).ShouldBeEmpty();
        output.GetDiagnostics(TestContext.Current.CancellationToken).Where(d => d.Severity == DiagnosticSeverity.Error).ShouldBeEmpty();

        var unity = CSharpGeneratorDriver.Create([UnityGenerator("AmberIndex.Generators.TypedTokensGenerator")], [file], new CSharpParseOptions(LanguageVersion.CSharp9), OptionsFor(file))
            .RunGenerators(Compilation(), TestContext.Current.CancellationToken);
        unity.GetRunResult().Results.Single().GeneratedSources.Single().SourceText.ToString().ShouldBe(source);
        return source;
    }

    // Every declared type and member, in source order, as kind and name.
    private static List<string> Members(string source) =>
        CSharpSyntaxTree.ParseText(source, new CSharpParseOptions(LanguageVersion.CSharp9)).GetRoot().DescendantNodes().OfType<MemberDeclarationSyntax>()
            .Select(member => member switch
            {
                ClassDeclarationSyntax c => "class " + c.Identifier.ValueText,
                FieldDeclarationSyntax f => "field " + string.Join(",", f.Declaration.Variables.Select(v => v.Identifier.ValueText)),
                PropertyDeclarationSyntax p => "property " + p.Identifier.ValueText,
                MethodDeclarationSyntax m => "method " + m.Identifier.ValueText,
                BaseNamespaceDeclarationSyntax => null,
                _ => "other " + member.Kind(),
            })
            .Where(text => text is not null)
            .Select(text => text!)
            .ToList();
}
