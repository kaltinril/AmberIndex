using System;
using Microsoft.CodeAnalysis;
using Microsoft.CodeAnalysis.Text;

namespace AmberIndex.Generators;

/// <summary>
/// What the generator produces for one token file: its source and its diagnostics, compared by value so the incremental
/// pipeline emits nothing again when a change leaves both as they were.
/// </summary>
internal sealed class GeneratedFile : IEquatable<GeneratedFile>
{
    public GeneratedFile(string path, string hintName, string source, FileDiagnostic[] diagnostics)
    {
        Path = path;
        HintName = hintName;
        Source = source;
        Diagnostics = diagnostics;
    }

    public string Path { get; }

    public string HintName { get; }

    public string Source { get; }

    public FileDiagnostic[] Diagnostics { get; }

    public Diagnostic ToDiagnostic(FileDiagnostic diagnostic) =>
        Diagnostic.Create(diagnostic.Descriptor, Location.Create(Path, default(TextSpan), default(LinePositionSpan)), diagnostic.Message);

    public bool Equals(GeneratedFile? other)
    {
        if (other is null || Path != other.Path || HintName != other.HintName || Source != other.Source || Diagnostics.Length != other.Diagnostics.Length)
        {
            return false;
        }

        for (var i = 0; i < Diagnostics.Length; i++)
        {
            if (!Diagnostics[i].Equals(other.Diagnostics[i]))
            {
                return false;
            }
        }

        return true;
    }

    public override bool Equals(object? obj) => Equals(obj as GeneratedFile);

    public override int GetHashCode() => StringComparer.Ordinal.GetHashCode(Source);
}

/// <summary>A diagnostic about a token file, kept as its descriptor and message until it is reported.</summary>
internal readonly struct FileDiagnostic : IEquatable<FileDiagnostic>
{
    public FileDiagnostic(DiagnosticDescriptor descriptor, string message)
    {
        Descriptor = descriptor;
        Message = message;
    }

    public DiagnosticDescriptor Descriptor { get; }

    public string Message { get; }

    public bool Equals(FileDiagnostic other) => Descriptor.Id == other.Descriptor.Id && Message == other.Message;

    public override bool Equals(object? obj) => obj is FileDiagnostic other && Equals(other);

    public override int GetHashCode() => StringComparer.Ordinal.GetHashCode(Message);
}
