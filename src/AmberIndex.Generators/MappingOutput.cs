using System;
using System.Linq;
using Microsoft.CodeAnalysis;
using Microsoft.CodeAnalysis.Text;

namespace AmberIndex.Generators;

/// <summary>
/// A diagnostic kept as values (descriptor, file, span and formatted arguments) until it is reported, so a generator's
/// result holds no symbol or syntax tree and compares by value across compilations (Roslyn then reuses it).
/// </summary>
internal sealed class DiagnosticInfo : IEquatable<DiagnosticInfo>
{
    private DiagnosticInfo(DiagnosticDescriptor descriptor, SourceSpot spot, string[] arguments)
    {
        Descriptor = descriptor;
        Spot = spot;
        Arguments = arguments;
    }

    public DiagnosticDescriptor Descriptor { get; }

    public SourceSpot Spot { get; }

    public string[] Arguments { get; }

    public static DiagnosticInfo Create(DiagnosticDescriptor descriptor, Location? location, params object?[] arguments) =>
        new(descriptor, SourceSpot.Of(location), arguments.Select(a => a?.ToString() ?? string.Empty).ToArray());

    public static DiagnosticInfo Create(DiagnosticDescriptor descriptor, SourceSpot spot, params string[] arguments) => new(descriptor, spot, arguments);

    public Diagnostic ToDiagnostic() => Diagnostic.Create(Descriptor, Spot.ToLocation(), Arguments);

    public bool Equals(DiagnosticInfo? other) =>
        other is not null && Descriptor.Id == other.Descriptor.Id && Descriptor.DefaultSeverity == other.Descriptor.DefaultSeverity
        && Spot.Equals(other.Spot) && Arguments.SequenceEqual(other.Arguments, StringComparer.Ordinal);

    public override bool Equals(object? obj) => Equals(obj as DiagnosticInfo);

    public override int GetHashCode() => StringComparer.Ordinal.GetHashCode(Descriptor.Id) ^ Spot.GetHashCode();
}

/// <summary>Where in a source file a diagnostic points, as values; reported as a location in that file.</summary>
internal readonly struct SourceSpot : IEquatable<SourceSpot>
{
    private SourceSpot(string? path, TextSpan span, LinePositionSpan lines)
    {
        Path = path;
        Span = span;
        Lines = lines;
    }

    public string? Path { get; }

    public TextSpan Span { get; }

    public LinePositionSpan Lines { get; }

    public static SourceSpot Of(Location? location)
    {
        if (location is null || location == Location.None)
        {
            return default;
        }

        var lines = location.GetLineSpan();
        return new SourceSpot(lines.Path, location.SourceSpan, lines.Span);
    }

    public Location ToLocation() => Path is null ? Location.None : Location.Create(Path, Span, Lines);

    public bool Equals(SourceSpot other) => Path == other.Path && Span == other.Span && Lines == other.Lines;

    public override bool Equals(object? obj) => obj is SourceSpot other && Equals(other);

    public override int GetHashCode() => (Path is null ? 0 : StringComparer.Ordinal.GetHashCode(Path)) ^ Span.GetHashCode();

    public override string ToString() => Path + "@" + Span.Start.ToString(System.Globalization.CultureInfo.InvariantCulture) + "+" + Span.Length.ToString(System.Globalization.CultureInfo.InvariantCulture);
}

/// <summary>What a mapping generator produces for one context: its source (none after an error) and its diagnostics, compared by value.</summary>
internal sealed class MappingOutput : IEquatable<MappingOutput>
{
    public MappingOutput(string hintName, string? source, DiagnosticInfo[] diagnostics)
    {
        HintName = hintName;
        Source = source;
        Diagnostics = diagnostics;
    }

    public string HintName { get; }

    public string? Source { get; }

    public DiagnosticInfo[] Diagnostics { get; }

    public void Report(Action<string, string> addSource, Action<Diagnostic> reportDiagnostic)
    {
        foreach (var diagnostic in Diagnostics)
        {
            reportDiagnostic(diagnostic.ToDiagnostic());
        }

        if (Source is not null)
        {
            addSource(HintName, Source);
        }
    }

    public bool Equals(MappingOutput? other) =>
        other is not null && HintName == other.HintName && Source == other.Source && Diagnostics.SequenceEqual(other.Diagnostics);

    public override bool Equals(object? obj) => Equals(obj as MappingOutput);

    public override int GetHashCode() => StringComparer.Ordinal.GetHashCode(HintName) ^ (Source is null ? 0 : StringComparer.Ordinal.GetHashCode(Source));
}
