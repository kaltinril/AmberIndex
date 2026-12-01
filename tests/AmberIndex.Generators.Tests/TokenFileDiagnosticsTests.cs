using System;
using System.Globalization;
using System.Linq;
using Microsoft.CodeAnalysis;
using Shouldly;
using Xunit;
using static AmberIndex.Generators.Tests.GeneratorHarness;

namespace AmberIndex.Generators.Tests;

/// <summary>
/// F09.4: every problem the core finds in a token file is a compiler diagnostic at its file, line and column, with the
/// core's own message, an error for the core's errors and Info for its warnings, and an ID and title from its
/// <see cref="TokenErrorKind"/> (phase-09 Decisions, F09.4).
/// </summary>
public sealed class TokenFileDiagnosticsTests
{
    private const string Path = "C:/game/game.tokens.json";

    [Theory]
    [InlineData("{\n  \"Enemy\": {\"$type\": \"number\",\n    \"Speed\": {\"$value\": 1}", "AMB0001", "MalformedJson", DiagnosticSeverity.Error)]
    [InlineData("{\n  \"Enemy\": {\n    \"Speed\": {\"$value\": 1}}}", "AMB0017", "MissingType", DiagnosticSeverity.Error)]
    [InlineData("{\n  \"Enemy\": {\"$type\": \"number\",\n    \"Speed\": {\"$value\": \"{Enemy.Range}\"}, \"Range\": {\"$value\": \"{Enemy.Speed}\"}}}", "AMB0024", "CircularAlias", DiagnosticSeverity.Error)]
    [InlineData("{\n  \"Enemy\": {\"$type\": \"number\",\n    \"Sp{eed\": {\"$value\": 1}}}", "AMB0008", "InvalidName", DiagnosticSeverity.Error)]
    public void A_problem_in_the_file_is_a_diagnostic_at_its_line(string json, string id, string kind, DiagnosticSeverity severity)
    {
        var tokens = new TokenSet();
        tokens.AddLayer(TokenDocument.Load(json));
        var expected = tokens.Errors.Where(e => e.Kind.ToString() == kind).ToArray();
        expected.ShouldNotBeEmpty();
        expected.ShouldAllBe(e => e.Line > 1);

        var (_, _, diagnostics) = Run(new TokenFile(Path, json, "GameTokens"));

        var reported = diagnostics.Where(d => d.Id == id).ToArray();
        reported.Select(d => (d.Severity, d.Descriptor.Title.ToString(CultureInfo.InvariantCulture), d.GetMessage(CultureInfo.InvariantCulture), Position(d)))
            .ShouldBe(expected.Select(e => (severity, kind, e.Message, (Path, e.Line, e.Column))));
    }

    // A warning in the core is Info here, so a consumer building with warnings as errors is not stopped by a non-standard
    // type or unit a design tool wrote; a file with no problem reports nothing.
    [Fact]
    public void Severity_follows_the_core()
    {
        var json = "{\"flags\": {\"godMode\": {\"$type\": \"boolean\", \"$value\": false}}}";

        var (_, _, diagnostics) = Run(new TokenFile(Path, json, "GameTokens"));

        diagnostics.Select(d => (d.Id, d.Severity, d.Descriptor.Title.ToString(CultureInfo.InvariantCulture))).ShouldBe([("AMB0018", DiagnosticSeverity.Info, "UnknownType")]);
        Run(new TokenFile(Path, "{\"a\": {\"$type\": \"number\", \"$value\": 1}}", "GameTokens")).Diagnostics.ShouldBeEmpty();
    }

    // The documented rule: AMB, then the kind's number plus one in four digits, titled with the kind's name.
    [Fact]
    public void Every_kind_has_its_ID()
    {
        foreach (var kind in (TokenErrorKind[])Enum.GetValues(typeof(TokenErrorKind)))
        {
            foreach (var severity in new[] { TokenErrorSeverity.Error, TokenErrorSeverity.Warning })
            {
                var descriptor = GeneratorDiagnostics.For(kind, severity);
                descriptor.Id.ShouldBe("AMB" + ((int)kind + 1).ToString("D4", CultureInfo.InvariantCulture));
                descriptor.Title.ToString(CultureInfo.InvariantCulture).ShouldBe(kind.ToString());
                descriptor.DefaultSeverity.ShouldBe(severity == TokenErrorSeverity.Error ? DiagnosticSeverity.Error : DiagnosticSeverity.Info);
            }
        }
    }

    private static (string, int, int) Position(Diagnostic diagnostic)
    {
        var span = diagnostic.Location.GetLineSpan();
        return (span.Path, span.StartLinePosition.Line + 1, span.StartLinePosition.Character + 1);
    }
}
