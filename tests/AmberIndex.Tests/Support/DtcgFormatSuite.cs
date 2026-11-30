using System;
using System.Collections.Generic;
using System.Text.Json;

namespace AmberIndex.Tests.Support;

/// <summary>The vendored DTCG Format Module 2025.10 suite: its folder and the tests its manifest lists.</summary>
internal static class DtcgFormatSuite
{
    /// <summary>The suite's folder under <c>Fixtures/</c>; manifest inputs are relative to it.</summary>
    public const string Folder = VendoredFixtures.DtcgTestSuiteFolder + "tests/2025.10/format/";

    /// <summary>Gets every manifest test in manifest order: its input path and whether it is a positive test.</summary>
    public static IReadOnlyList<(string Input, bool Positive)> Manifest { get; } = LoadManifest();

    private static List<(string Input, bool Positive)> LoadManifest()
    {
        using var document = JsonDocument.Parse(Fixture.ReadBytes(Folder + "manifest.json"));
        var tests = new List<(string, bool)>();
        foreach (var test in document.RootElement.GetProperty("tests").EnumerateArray())
        {
            var kind = test.GetProperty("type").GetString();
            var positive = kind switch
            {
                "PositiveEvaluationTest" => true,
                "NegativeEvaluationTest" => false,
                _ => throw new InvalidOperationException($"Unknown manifest test type '{kind}'."),
            };
            tests.Add((test.GetProperty("input").GetString()!, positive));
        }

        return tests;
    }
}
