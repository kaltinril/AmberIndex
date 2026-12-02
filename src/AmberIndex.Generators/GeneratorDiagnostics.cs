using Microsoft.CodeAnalysis;

namespace AmberIndex.Generators;

/// <summary>
/// The generator's diagnostics: AMB0001 to AMB0499 for the problems the core finds in a token file (phase-09 Decisions,
/// F09.4), AMB0501 to AMB0699 for the mapping generators, and AMB1001 onward for its own (F09.3). Its own are warnings: the file is valid DTCG and other tools and
/// consumers share it, so a name the generator cannot use costs only that accessor.
/// </summary>
internal static class GeneratorDiagnostics
{
    private const string Category = "AmberIndex";

    public static readonly DiagnosticDescriptor IdentifierCollision = new(
        "AMB1001", "Token names share an identifier", "{0}", Category, DiagnosticSeverity.Warning, isEnabledByDefault: true);

    public static readonly DiagnosticDescriptor ReservedIdentifier = new(
        "AMB1002", "Token name is a reserved identifier", "{0}", Category, DiagnosticSeverity.Warning, isEnabledByDefault: true);

    public static readonly DiagnosticDescriptor SourceTooLarge = new(
        "AMB1003", "Token file is too large for accessors", "{0}", Category, DiagnosticSeverity.Warning, isEnabledByDefault: true);

    // Two per kind, error and warning, made on first use; a race only makes an equal descriptor twice.
    private static readonly DiagnosticDescriptor?[] ForKinds = new DiagnosticDescriptor?[2 * (MaxKind() + 1)];

    /// <summary>
    /// The diagnostic for a problem the core reports as a <see cref="TokenError"/>: AMB, then the kind's number plus one in
    /// four digits (<see cref="TokenErrorKind.MalformedJson"/> is AMB0001), titled with the kind's name, so a compile-time
    /// report names what the runtime's does. The core's errors are errors; its warnings are Info, so a consumer who builds
    /// with warnings as errors is never stopped by a non-standard type or unit a design tool wrote (phase-09 Decisions,
    /// F09.4).
    /// </summary>
    public static DiagnosticDescriptor For(TokenErrorKind kind, TokenErrorSeverity severity)
    {
        var index = (2 * (int)kind) + (severity == TokenErrorSeverity.Error ? 0 : 1);
        return ForKinds[index] ??= new DiagnosticDescriptor(
            "AMB" + ((int)kind + 1).ToString("D4", System.Globalization.CultureInfo.InvariantCulture),
            kind.ToString(),
            "{0}",
            Category,
            severity == TokenErrorSeverity.Error ? DiagnosticSeverity.Error : DiagnosticSeverity.Info,
            isEnabledByDefault: true);
    }

    private static int MaxKind()
    {
        var max = 0;
        foreach (int kind in System.Enum.GetValues(typeof(TokenErrorKind)))
        {
            max = System.Math.Max(max, kind);
        }

        return max;
    }
}
