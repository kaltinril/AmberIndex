using Microsoft.CodeAnalysis;

namespace AmberIndex.Generators;

/// <summary>
/// The typed-accessor generator's own diagnostics (AMB1001 onward; phase-09 Decisions, F09.3). Each is a warning: the
/// file is valid DTCG and other tools and consumers share it, so a name the generator cannot use costs only that accessor.
/// </summary>
internal static class GeneratorDiagnostics
{
    private const string Category = "AmberIndex";

    public static readonly DiagnosticDescriptor IdentifierCollision = new(
        "AMB1001", "Token names share an identifier", "{0}", Category, DiagnosticSeverity.Warning, isEnabledByDefault: true);

    public static readonly DiagnosticDescriptor ReservedIdentifier = new(
        "AMB1002", "Token name is a reserved identifier", "{0}", Category, DiagnosticSeverity.Warning, isEnabledByDefault: true);
}
