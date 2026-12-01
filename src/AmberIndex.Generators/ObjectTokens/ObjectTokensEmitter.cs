using System.Collections.Generic;
using System.Text;
using Microsoft.CodeAnalysis;

namespace AmberIndex.Generators.ObjectTokens;

/// <summary>Writes a context's generated part: one <c>ToDocument</c> and <c>Update</c> per root type, and a writer per group type.</summary>
internal static class ObjectTokensEmitter
{
    public static string Emit(INamedTypeSymbol context, List<(INamedTypeSymbol Type, string Writer)> roots, ObjectTokensAnalyzer.Analysis analysis)
    {
        var body = new StringBuilder();
        foreach (var (field, type) in analysis.Converters)
        {
            body.Append("private static readonly ").Append(type).Append(' ').Append(field).Append(" = new ").Append(type).Append("();\n\n");
        }

        foreach (var (type, writer) in roots)
        {
            var name = type.ToDisplayString(SymbolDisplayFormat.FullyQualifiedFormat);
            body.Append("/// <summary>Writes <paramref name=\"value\"/> as a new token document.</summary>\n");
            body.Append("/// <param name=\"value\">The object to write.</param>\n");
            body.Append("/// <returns>A new document holding the object's members as tokens and groups.</returns>\n");
            body.Append("public static global::AmberIndex.TokenDocument ToDocument(").Append(name).Append(" value)\n{\n");
            if (type.IsReferenceType)
            {
                body.Append("    if (value is null)\n    {\n        throw new global::System.ArgumentNullException(nameof(value));\n    }\n\n");
            }

            body.Append("    var builder = new global::AmberIndex.TokenDocumentBuilder();\n");
            body.Append("    ").Append(writer).Append("(builder, \"\", value);\n");
            body.Append("    return builder.Build();\n}\n\n");

            body.Append("/// <summary>Updates <paramref name=\"document\"/> from <paramref name=\"value\"/>, changing only what differs.</summary>\n");
            body.Append("/// <param name=\"document\">The document to update.</param>\n");
            body.Append("/// <param name=\"value\">The object to write.</param>\n");
            body.Append("/// <param name=\"options\">What to do with tokens the object has no member for and with references; null for the defaults.</param>\n");
            body.Append("/// <returns>The result: the paths changed, added and removed, or why nothing was applied.</returns>\n");
            body.Append("public static global::AmberIndex.TokenUpdateResult Update(global::AmberIndex.TokenDocument document, ").Append(name).Append(" value, global::AmberIndex.TokenUpdateOptions? options = null)\n{\n");
            body.Append("    if (document is null)\n    {\n        throw new global::System.ArgumentNullException(nameof(document));\n    }\n\n");
            body.Append("    return document.UpdateFrom(ToDocument(value), options);\n}\n\n");
        }

        foreach (var (name, type, writer) in analysis.Methods)
        {
            body.Append("private static void ").Append(name).Append("(global::AmberIndex.TokenDocumentBuilder builder, string prefix, ").Append(type).Append(" value)\n{\n");
            body.Append(Dedent(writer));
            body.Append("}\n\n");
        }

        return GeneratedPart.Wrap(context, "object to token", body.ToString());
    }

    // Writer bodies are built at statement indent 12; a method body's statements sit at 4.
    private static string Dedent(string body)
    {
        var text = new StringBuilder();
        foreach (var line in body.Split('\n'))
        {
            if (line.Length > 0)
            {
                text.Append(line.StartsWith("        ", System.StringComparison.Ordinal) ? line.Substring(8) : "    " + line.TrimStart()).Append('\n');
            }
        }

        return text.ToString();
    }
}
