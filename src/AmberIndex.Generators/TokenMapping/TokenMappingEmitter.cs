using System;
using System.Collections.Generic;
using System.Globalization;
using System.Linq;
using System.Text;
using Microsoft.CodeAnalysis;
using static AmberIndex.Generators.TokenMapping.TokenMappingAnalyzer;

namespace AmberIndex.Generators.TokenMapping;

/// <summary>
/// Writes a context's generated part: <c>Populate</c>, <c>Create</c> and <c>Bind</c> per root type; a shape, a reader and
/// a creator per group type; the converters and enum checks they use.
/// </summary>
internal static class TokenMappingEmitter
{
    private const string Set = "global::AmberIndex.TokenSet";
    private const string Scope = "global::AmberIndex.TokenScope";
    private const string Result = "global::AmberIndex.Mapping.TokenMappingResult";
    private const string Shape = "global::AmberIndex.Mapping.TokenMappingShape";

    public static string Emit(INamedTypeSymbol context, List<Mapped> roots, Analysis analysis)
    {
        var body = new StringBuilder();
        foreach (var (field, type) in analysis.Converters)
        {
            body.Append("private static readonly ").Append(type).Append(' ').Append(field).Append(" = new ").Append(type).Append("();\n\n");
        }

        foreach (var type in analysis.Completed)
        {
            body.Append("private static readonly ").Append(Shape).Append(' ').Append(type.Shape).Append(" = new ").Append(Shape).Append("(\n");
            body.Append("    new string[] { ").Append(string.Join(", ", type.Members.Select(m => Literal(m.Display)))).Append(" },\n");
            body.Append("    new string?[] { ").Append(string.Join(", ", type.Members.Select(m => m.AbsoluteGroup is null ? Literal(m.Name) : "null"))).Append(" },\n");
            body.Append("    new string?[] { ").Append(string.Join(", ", type.Members.Select(m => m.Alternative is null ? "null" : Literal(m.Alternative)))).Append(" },\n");
            body.Append("    new ").Append(Shape).Append("?[] { ").Append(string.Join(", ", type.Members.Select(m => m.Group?.Shape ?? "null"))).Append(" },\n");
            body.Append("    ").Append(analysis.IgnoreCase ? "true" : "false").Append(");\n\n");
        }

        foreach (var root in roots)
        {
            Roots(body, root);
        }

        foreach (var type in analysis.Completed)
        {
            var target = (type.Type.IsValueType ? "ref " : string.Empty) + type.Name + " target";
            body.Append("private static void ").Append(type.Reader).Append('(').Append(target).Append(", ").Append(Set).Append(" set, ").Append(Scope)
                .Append(" scope, int at, ref ").Append(Collector).Append(" c)\n{\n").Append(type.ReaderBody).Append("}\n\n");
            if (type.CanCreate)
            {
                body.Append("private static ").Append(type.Name).Append(' ').Append(type.Creator).Append('(').Append(Set).Append(" set, ").Append(Scope)
                    .Append(" scope, int at, ref ").Append(Collector).Append(" c)\n{\n").Append(type.CreatorBody).Append("}\n\n");
            }
        }

        foreach (var (method, type) in analysis.Enums)
        {
            Enum(body, method, type);
        }

        return GeneratedPart.Wrap(context, "token to object", body.ToString());
    }

    private static void Roots(StringBuilder body, Mapped root)
    {
        var isStruct = root.Type.IsValueType;
        body.Append("/// <summary>Reads <paramref name=\"target\"/>'s members from the tokens below <paramref name=\"basePath\"/>; a member with no token keeps its value.</summary>\n");
        body.Append("/// <param name=\"target\">The object to fill.</param>\n");
        body.Append("/// <param name=\"set\">The token set to read.</param>\n");
        body.Append("/// <param name=\"basePath\">The dot path of the group the members are read from; empty for the root group.</param>\n");
        body.Append("/// <returns>What was read, what did not match and the problems; problems in the tokens never throw.</returns>\n");
        body.Append("public static ").Append(Result).Append(" Populate(").Append(isStruct ? "ref " : string.Empty).Append(root.Name).Append(" target, ").Append(Set).Append(" set, string basePath)\n{\n");
        if (!isStruct)
        {
            Guard(body, "target");
        }

        Guard(body, "set");
        Guard(body, "basePath");
        body.Append("    var scope = set.Scope(basePath);\n");
        body.Append("    var c = new ").Append(Collector).Append("(null);\n");
        body.Append("    ").Append(root.Reader).Append('(').Append(isStruct ? "ref " : string.Empty).Append("target, set, scope, 0, ref c);\n");
        body.Append("    return c.ToResult(").Append(root.Shape).Append(", scope);\n}\n\n");

        if (root.CanCreate)
        {
            body.Append("/// <summary>Creates a <see cref=\"").Append(Cref(root)).Append("\"/> from the tokens below <paramref name=\"basePath\"/>; a member with no token keeps its default.</summary>\n");
            body.Append("/// <param name=\"set\">The token set to read.</param>\n");
            body.Append("/// <param name=\"basePath\">The dot path of the group the members are read from; empty for the root group.</param>\n");
            body.Append("/// <param name=\"value\">The new object.</param>\n");
            body.Append("/// <returns>What was read, what did not match and the problems; problems in the tokens never throw.</returns>\n");
            body.Append("public static ").Append(Result).Append(" Create(").Append(Set).Append(" set, string basePath, out ").Append(root.Name).Append(" value)\n{\n");
            Guard(body, "set");
            Guard(body, "basePath");
            body.Append("    var scope = set.Scope(basePath);\n");
            body.Append("    var c = new ").Append(Collector).Append("(null);\n");
            body.Append("    value = ").Append(root.Creator).Append("(set, scope, 0, ref c);\n");
            body.Append("    return c.ToResult(").Append(root.Shape).Append(", scope);\n}\n\n");
        }

        if (!isStruct)
        {
            body.Append("/// <summary>Populates <paramref name=\"target\"/>, then after each change to <paramref name=\"set\"/> reads again the members whose tokens changed, on the thread that changed it, until the binding is disposed.</summary>\n");
            body.Append("/// <param name=\"target\">The object to keep up to date.</param>\n");
            body.Append("/// <param name=\"set\">The token set to follow.</param>\n");
            body.Append("/// <param name=\"basePath\">The dot path of the group the members are read from; empty for the root group.</param>\n");
            body.Append("/// <returns>The binding; dispose it to stop following the set.</returns>\n");
            body.Append("public static global::AmberIndex.Mapping.TokenBinding Bind(").Append(root.Name).Append(" target, ").Append(Set).Append(" set, string basePath)\n{\n");
            body.Append("    var initial = Populate(target, set, basePath);\n");
            body.Append("    return new global::AmberIndex.Mapping.TokenBinding(set, e =>\n    {\n");
            body.Append("        var scope = set.Scope(basePath);\n");
            body.Append("        var c = new ").Append(Collector).Append("(e);\n");
            body.Append("        ").Append(root.Reader).Append("(target, set, scope, 0, ref c);\n");
            body.Append("        return c.ToResult(").Append(root.Shape).Append(", scope);\n");
            body.Append("    }, initial);\n}\n\n");
        }
    }

    // A number reads into an enum only as one of its defined values (no reflection, no Enum.IsDefined).
    private static void Enum(StringBuilder body, string method, INamedTypeSymbol type)
    {
        body.Append("private static bool ").Append(method).Append("(ref ").Append(Collector).Append(" c, ").Append(Scope)
            .Append(" scope, string name, int ordinal, string member, double value)\n{\n    switch (value)\n    {\n");
        var unsigned = type.EnumUnderlyingType!.SpecialType is SpecialType.System_Byte or SpecialType.System_UInt16 or SpecialType.System_UInt32 or SpecialType.System_UInt64;
        var seen = new HashSet<string>(StringComparer.Ordinal);
        foreach (var field in type.GetMembers().OfType<IFieldSymbol>())
        {
            if (field.HasConstantValue && field.ConstantValue is { } constant)
            {
                var text = unsigned
                    ? Convert.ToUInt64(constant, CultureInfo.InvariantCulture).ToString(CultureInfo.InvariantCulture)
                    : Convert.ToInt64(constant, CultureInfo.InvariantCulture).ToString(CultureInfo.InvariantCulture);
                if (seen.Add(text))
                {
                    body.Append("        case ").Append(text).Append("d:\n");
                }
            }
        }

        if (seen.Count > 0)
        {
            body.Append("            return true;\n");
        }

        body.Append("        default:\n            c.Failed(scope, name, ordinal, member, ")
            .Append(Literal("The value is not one of the values of '" + type.ToDisplayString() + "'.")).Append(");\n            return false;\n    }\n}\n\n");
    }

    private static void Guard(StringBuilder body, string parameter) =>
        body.Append("    if (").Append(parameter).Append(" is null)\n    {\n        throw new global::System.ArgumentNullException(nameof(").Append(parameter).Append("));\n    }\n\n");

    private static string Cref(Mapped root) => root.Type.ToDisplayString(SymbolDisplayFormat.CSharpErrorMessageFormat).Replace('<', '{').Replace('>', '}');
}
