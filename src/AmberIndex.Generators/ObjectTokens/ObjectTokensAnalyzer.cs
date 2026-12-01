using System;
using System.Collections.Generic;
using System.Linq;
using System.Text;
using Microsoft.CodeAnalysis;
using Microsoft.CodeAnalysis.CSharp;

namespace AmberIndex.Generators.ObjectTokens;

/// <summary>What a context generates: its source, and the diagnostics its mapping raises.</summary>
internal sealed class ObjectTokensResult
{
    public ObjectTokensResult(string hintName, string? source, IReadOnlyList<Diagnostic> diagnostics)
    {
        HintName = hintName;
        Source = source;
        Diagnostics = diagnostics;
    }

    public string HintName { get; }

    public string? Source { get; }

    public IReadOnlyList<Diagnostic> Diagnostics { get; }
}

/// <summary>
/// Maps a context's types to token writers by the shared mapping rules (plan/phase-05-appendix/mapping-rules.md) and
/// emits them. Generated code compiles at C# 9 (Unity) with nullable warnings as errors; it uses no reflection.
/// </summary>
internal static class ObjectTokensAnalyzer
{
    public const string SerializableAttribute = "AmberIndex.Mapping.TokenSerializableAttribute";

    private const string Category = "AmberIndex.Generators";

    // The mapping walks a type graph, not data, so this only bounds what a type graph without cycles can nest, under the
    // document's own 64 levels.
    private const int MaxDepth = 60;

    private static readonly string[] ValueTypes =
    [
        "TokenDimension", "TokenDuration", "TokenColor", "TokenFontWeight", "TokenFontFamily", "TokenCubicBezier",
        "TokenStrokeStyle", "TokenBorder", "TokenTransition", "TokenShadow", "TokenGradient", "TokenTypography",
    ];

    private static readonly Dictionary<string, string> TypeOfValue = new(StringComparer.Ordinal)
    {
        ["Double"] = "number", ["TokenDimension"] = "dimension", ["TokenDuration"] = "duration", ["TokenColor"] = "color",
        ["TokenFontWeight"] = "fontWeight", ["TokenFontFamily"] = "fontFamily", ["TokenCubicBezier"] = "cubicBezier",
        ["TokenStrokeStyle"] = "strokeStyle", ["TokenBorder"] = "border", ["TokenTransition"] = "transition",
        ["TokenShadow"] = "shadow", ["TokenGradient"] = "gradient", ["TokenTypography"] = "typography",
    };

    public static readonly DiagnosticDescriptor Unsupported = new(
        "AMB0501", "Member type has no token mapping",
        "The member '{0}' has the type '{1}', which has no DTCG mapping; add [TokenConverter] or [TokenIgnore]",
        Category, DiagnosticSeverity.Error, isEnabledByDefault: true);

    public static readonly DiagnosticDescriptor NoOfficialType = new(
        "AMB0502", "Member type has no official DTCG type",
        "The member '{0}' has the type '{1}', which no official DTCG type holds; map it with [TokenType], [TokenConverter] or leave it out with [TokenIgnore]",
        Category, DiagnosticSeverity.Error, isEnabledByDefault: true);

    public static readonly DiagnosticDescriptor BadConverter = new(
        "AMB0503", "Converter cannot be used",
        "The converter '{0}' for member '{1}' must implement ITokenConverter<{2}, TValue> with TValue double or a DTCG value type, and have a public parameterless constructor",
        Category, DiagnosticSeverity.Error, isEnabledByDefault: true);

    public static readonly DiagnosticDescriptor Cycle = new(
        "AMB0504", "Type contains itself",
        "The member '{0}' makes the type '{1}' contain itself; a token document is a tree",
        Category, DiagnosticSeverity.Error, isEnabledByDefault: true);

    public static readonly DiagnosticDescriptor TooDeep = new(
        "AMB0505", "Mapping nests too deep",
        "The member '{0}' nests groups deeper than a token document allows",
        Category, DiagnosticSeverity.Error, isEnabledByDefault: true);

    public static readonly DiagnosticDescriptor InvalidName = new(
        "AMB0506", "Token name is not valid in DTCG",
        "The member '{0}' would be named '{1}', which DTCG does not allow: a name is not empty, does not start with '$' and holds no '{{', '}}' or '.' (spec 5.1.1)",
        Category, DiagnosticSeverity.Error, isEnabledByDefault: true);

    public static readonly DiagnosticDescriptor DuplicateName = new(
        "AMB0507", "Two members have one token name",
        "The members '{0}' and '{1}' of '{2}' are both named '{3}'",
        Category, DiagnosticSeverity.Error, isEnabledByDefault: true);

    public static readonly DiagnosticDescriptor TypeDoesNotFit = new(
        "AMB0508", "TokenType does not fit the member",
        "The member '{0}' of type '{1}' cannot be written as a '{2}' token",
        Category, DiagnosticSeverity.Error, isEnabledByDefault: true);

    public static ObjectTokensResult Analyze(INamedTypeSymbol context, Compilation compilation)
    {
        var hintName = context.ToDisplayString().Replace('<', '_').Replace('>', '_') + ".ObjectTokens.g.cs";
        var analysis = new Analysis(compilation, context);
        var roots = new List<(INamedTypeSymbol Type, string Writer)>();
        foreach (var attribute in context.GetAttributes())
        {
            if (attribute.AttributeClass?.ToDisplayString() == SerializableAttribute
                && attribute.ConstructorArguments.Length == 1 && attribute.ConstructorArguments[0].Value is INamedTypeSymbol type)
            {
                var location = attribute.ApplicationSyntaxReference?.GetSyntax().GetLocation() ?? context.Locations.FirstOrDefault();
                if (analysis.Writer(type, [], location) is { } writer)
                {
                    roots.Add((type, writer));
                }
            }
        }

        if (analysis.Diagnostics.Count > 0)
        {
            return new ObjectTokensResult(hintName, null, analysis.Diagnostics);
        }

        return new ObjectTokensResult(hintName, ObjectTokensEmitter.Emit(context, roots, analysis), analysis.Diagnostics);
    }

    private static string Literal(string text) => SymbolDisplay.FormatLiteral(text, quote: true);

    /// <summary>The mapping of one context: a writer method per group type, and the converters it creates.</summary>
    internal sealed class Analysis
    {
        private readonly Compilation compilation;
        private readonly Dictionary<ITypeSymbol, string> writers = new(SymbolEqualityComparer.Default);
        private readonly Dictionary<ITypeSymbol, string> converters = new(SymbolEqualityComparer.Default);

        public Analysis(Compilation compilation, INamedTypeSymbol context)
        {
            this.compilation = compilation;
            Policy = NamingPolicy(context);
        }

        public List<Diagnostic> Diagnostics { get; } = [];

        // Each group type's writer method name and body, in the order first met.
        public List<(string Name, string Type, string Body)> Methods { get; } = [];

        public IEnumerable<(string Field, string Type)> Converters => converters.Select(c => (c.Value, c.Key.ToDisplayString(SymbolDisplayFormat.FullyQualifiedFormat)));

        private int Policy { get; }

        // The writer method for a group type, written once; null when its mapping raises a diagnostic.
        public string? Writer(INamedTypeSymbol type, List<ITypeSymbol> path, Location? location)
        {
            if (writers.TryGetValue(type, out var known))
            {
                return known;
            }

            var name = "__Write" + writers.Count.ToString(System.Globalization.CultureInfo.InvariantCulture);
            writers[type] = name;
            var index = Methods.Count;
            Methods.Add((name, type.ToDisplayString(SymbolDisplayFormat.FullyQualifiedFormat), string.Empty));
            path.Add(type);
            var body = new StringBuilder();
            var names = new Dictionary<string, ISymbol>(StringComparer.Ordinal);
            foreach (var member in Members(type))
            {
                Member(type, member, path, names, body);
            }

            path.RemoveAt(path.Count - 1);
            Methods[index] = (name, Methods[index].Type, body.ToString());
            return name;
        }

        private static IEnumerable<ISymbol> Members(INamedTypeSymbol type)
        {
            var chain = new List<INamedTypeSymbol>();
            for (var current = type; current is not null && current.SpecialType != SpecialType.System_Object && current.SpecialType != SpecialType.System_ValueType; current = current.BaseType)
            {
                chain.Insert(0, current);
            }

            foreach (var declaring in chain)
            {
                foreach (var member in declaring.GetMembers())
                {
                    if (member.IsStatic || member.DeclaredAccessibility != Accessibility.Public || member.IsImplicitlyDeclared)
                    {
                        continue;
                    }

                    if (member is IPropertySymbol { IsIndexer: false, GetMethod: { DeclaredAccessibility: Accessibility.Public } } || member is IFieldSymbol)
                    {
                        yield return member;
                    }
                }
            }
        }

        private void Member(INamedTypeSymbol owner, ISymbol member, List<ITypeSymbol> path, Dictionary<string, ISymbol> names, StringBuilder body)
        {
            var attributes = member.GetAttributes();
            if (Has(attributes, "TokenIgnoreAttribute"))
            {
                return;
            }

            var location = member.Locations.FirstOrDefault();
            var tokenName = Argument(attributes, "TokenNameAttribute") ?? Apply(member.Name);
            if (!IsValidName(tokenName))
            {
                Diagnostics.Add(Diagnostic.Create(InvalidName, location, member.Name, tokenName));
                return;
            }

            if (names.TryGetValue(tokenName, out var other))
            {
                Diagnostics.Add(Diagnostic.Create(DuplicateName, location, other.Name, member.Name, owner.Name, tokenName));
                return;
            }

            names[tokenName] = member;
            var memberType = member is IPropertySymbol property ? property.Type : ((IFieldSymbol)member).Type;
            var path2 = "prefix + " + Literal(tokenName);
            var write = Value(member, memberType, attributes, "value." + member.Name, path2, path, location, depth: path.Count);
            if (write is null)
            {
                return;
            }

            body.Append(write);
            if (Argument(attributes, "TokenDescriptionAttribute") is { } description)
            {
                body.Append("            if (builder.Contains(").Append(path2).Append(")) builder.Describe(").Append(path2).Append(", ").Append(Literal(description)).Append(");\n");
            }

            if (attributes.FirstOrDefault(a => a.AttributeClass?.Name == "TokenDeprecatedAttribute") is { } deprecated)
            {
                body.Append("            if (builder.Contains(").Append(path2).Append(")) builder.Deprecate(").Append(path2);
                if (deprecated.ConstructorArguments.Length == 1 && deprecated.ConstructorArguments[0].Value is string reason)
                {
                    body.Append(", ").Append(Literal(reason));
                }

                body.Append(");\n");
            }
        }

        // The statements that write one member's value at path; null after a diagnostic.
        private string? Value(ISymbol member, ITypeSymbol type, IReadOnlyList<AttributeData> attributes, string expression, string path, List<ITypeSymbol> types, Location? location, int depth)
        {
            if (depth > MaxDepth)
            {
                Diagnostics.Add(Diagnostic.Create(TooDeep, location, member.Name));
                return null;
            }

            if (attributes.FirstOrDefault(a => a.AttributeClass?.Name == "TokenConverterAttribute") is { } converterAttribute)
            {
                return Converted(member, type, converterAttribute, expression, path, location);
            }

            var tokenType = Argument(attributes, "TokenTypeAttribute");
            if (type is INamedTypeSymbol { OriginalDefinition.SpecialType: SpecialType.System_Nullable_T } nullable)
            {
                var inner = Value(member, nullable.TypeArguments[0], attributes, "__v" + depth.ToString(System.Globalization.CultureInfo.InvariantCulture) + ".Value", path, types, location, depth);
                return inner is null ? null : Guard(expression, depth, inner, isNullable: true);
            }

            var natural = NaturalType(type);
            if (natural is not null)
            {
                if (tokenType is not null && tokenType != natural.Value.Type)
                {
                    Diagnostics.Add(Diagnostic.Create(TypeDoesNotFit, location, member.Name, type.ToDisplayString(), tokenType));
                    return null;
                }

                return "            builder.Token(" + path + ", " + natural.Value.Convert(expression) + ");\n";
            }

            if (type.SpecialType == SpecialType.System_String && tokenType == "fontFamily")
            {
                return Guard(expression, depth, "            builder.Token(" + path + ", new global::AmberIndex.TokenFontFamily(" + Local(depth) + "));\n", isNullable: false);
            }

            if (type.SpecialType is SpecialType.System_Boolean or SpecialType.System_String or SpecialType.System_Char)
            {
                Diagnostics.Add(tokenType is null
                    ? Diagnostic.Create(NoOfficialType, location, member.Name, type.ToDisplayString())
                    : Diagnostic.Create(TypeDoesNotFit, location, member.Name, type.ToDisplayString(), tokenType));
                return null;
            }

            if (tokenType is not null)
            {
                Diagnostics.Add(Diagnostic.Create(TypeDoesNotFit, location, member.Name, type.ToDisplayString(), tokenType));
                return null;
            }

            if (DictionaryValue(type) is { } valueType)
            {
                var entry = "__e" + depth.ToString(System.Globalization.CultureInfo.InvariantCulture);
                var inner = Value(member, valueType, [], entry + ".Value", path + " + \".\" + " + entry + ".Key", types, location, depth + 1);
                if (inner is null)
                {
                    return null;
                }

                var loop = "            builder.Group(" + path + ");\n            foreach (var " + entry + " in " + Local(depth) + ")\n            {\n" + Indent(inner) + "            }\n";
                return Guard(expression, depth, loop, isNullable: false);
            }

            if (type is INamedTypeSymbol { TypeKind: TypeKind.Class or TypeKind.Struct } group && IsGroupType(group))
            {
                if (types.Contains(group, SymbolEqualityComparer.Default))
                {
                    Diagnostics.Add(Diagnostic.Create(Cycle, location, member.Name, group.ToDisplayString()));
                    return null;
                }

                if (Writer(group, types, location) is not { } writer)
                {
                    return null;
                }

                var call = "            builder.Group(" + path + ");\n            " + writer + "(builder, " + path + " + \".\", " + Local(depth) + ");\n";
                return group.IsReferenceType ? Guard(expression, depth, call, isNullable: false) : "            {\n                var " + Local(depth) + " = " + expression + ";\n" + Indent(call) + "            }\n";
            }

            Diagnostics.Add(Diagnostic.Create(Unsupported, location, member.Name, type.ToDisplayString()));
            return null;
        }

        private string? Converted(ISymbol member, ITypeSymbol type, AttributeData attribute, string expression, string path, Location? location)
        {
            var converter = attribute.ConstructorArguments.Length == 1 ? attribute.ConstructorArguments[0].Value as INamedTypeSymbol : null;
            var face = converter?.AllInterfaces.FirstOrDefault(i =>
                i.OriginalDefinition.ToDisplayString() == "AmberIndex.Mapping.ITokenConverter<TModel, TValue>"
                && SymbolEqualityComparer.Default.Equals(i.TypeArguments[0], type));
            var usable = converter is not null && face is not null && !converter.IsAbstract
                && converter.InstanceConstructors.Any(c => c.Parameters.Length == 0 && c.DeclaredAccessibility == Accessibility.Public)
                && IsWritable(face.TypeArguments[1]);
            if (!usable)
            {
                Diagnostics.Add(Diagnostic.Create(BadConverter, location, converter?.ToDisplayString() ?? "?", member.Name, type.ToDisplayString()));
                return null;
            }

            if (!converters.TryGetValue(converter!, out var field))
            {
                field = "__converter" + converters.Count.ToString(System.Globalization.CultureInfo.InvariantCulture);
                converters[converter!] = field;
            }

            return "            builder.Token(" + path + ", " + field + ".ToToken(" + expression + "));\n";
        }

        // A null reference or an empty Nullable writes nothing (mapping rules, Nullable and null).
        private static string Guard(string expression, int depth, string statements, bool isNullable)
        {
            var local = isNullable ? "__v" + depth.ToString(System.Globalization.CultureInfo.InvariantCulture) : Local(depth);
            var test = isNullable ? local + ".HasValue" : local + " is not null";
            return "            {\n                var " + local + " = " + expression + ";\n                if (" + test + ")\n                {\n" + Indent(Indent(statements)) + "                }\n            }\n";
        }

        private static string Local(int depth) => "__m" + depth.ToString(System.Globalization.CultureInfo.InvariantCulture);

        private static string Indent(string statements)
        {
            var lines = statements.Split('\n');
            var text = new StringBuilder();
            foreach (var line in lines)
            {
                if (line.Length > 0)
                {
                    text.Append("    ").Append(line).Append('\n');
                }
            }

            return text.ToString();
        }

        // The DTCG type and value expression of a type the rules map to one token directly.
        private (string Type, Func<string, string> Convert)? NaturalType(ITypeSymbol type)
        {
            switch (type.SpecialType)
            {
                case SpecialType.System_Double:
                    return ("number", e => e);
                case SpecialType.System_Single or SpecialType.System_Decimal or SpecialType.System_Byte or SpecialType.System_SByte
                    or SpecialType.System_Int16 or SpecialType.System_UInt16 or SpecialType.System_Int32 or SpecialType.System_UInt32
                    or SpecialType.System_Int64 or SpecialType.System_UInt64:
                    return ("number", e => "(double)" + e);
            }

            if (type is INamedTypeSymbol { TypeKind: TypeKind.Enum, EnumUnderlyingType: { } underlying })
            {
                var cast = underlying.ToDisplayString(SymbolDisplayFormat.FullyQualifiedFormat);
                return ("number", e => "(double)(" + cast + ")" + e);
            }

            if (type.ToDisplayString() == "System.TimeSpan")
            {
                return ("duration", e => "new global::AmberIndex.TokenDuration(" + e + ".TotalMilliseconds, global::AmberIndex.TokenDurationUnit.Milliseconds)");
            }

            if (type.ContainingNamespace?.ToDisplayString() == "AmberIndex" && Array.IndexOf(ValueTypes, type.Name) >= 0)
            {
                return (TypeOfValue[type.Name], e => e);
            }

            return null;
        }

        private static bool IsWritable(ITypeSymbol value) =>
            value.SpecialType == SpecialType.System_Double
            || (value.ContainingNamespace?.ToDisplayString() == "AmberIndex" && Array.IndexOf(ValueTypes, value.Name) >= 0);

        // The value type of a string-keyed dictionary, or null.
        private ITypeSymbol? DictionaryValue(ITypeSymbol type)
        {
            if (type is not INamedTypeSymbol named)
            {
                return null;
            }

            foreach (var candidate in new[] { named }.Concat(named.AllInterfaces))
            {
                var definition = candidate.OriginalDefinition.ToDisplayString();
                if (definition is "System.Collections.Generic.IDictionary<TKey, TValue>" or "System.Collections.Generic.IReadOnlyDictionary<TKey, TValue>"
                    or "System.Collections.Generic.Dictionary<TKey, TValue>"
                    && candidate.TypeArguments[0].SpecialType == SpecialType.System_String)
                {
                    return candidate.TypeArguments[1];
                }
            }

            return null;
        }

        // A class or struct written as a group: not a collection, not a delegate, not a framework primitive.
        private bool IsGroupType(INamedTypeSymbol type)
        {
            if (type.SpecialType != SpecialType.None || type.TypeKind == TypeKind.Delegate)
            {
                return false;
            }

            var enumerable = compilation.GetSpecialType(SpecialType.System_Collections_IEnumerable);
            return !type.AllInterfaces.Any(i => SymbolEqualityComparer.Default.Equals(i, enumerable))
                && type.ContainingNamespace?.ToDisplayString() is not ("System" or "AmberIndex");
        }

        private string Apply(string name) => Policy switch
        {
            1 => name.Length == 0 ? name : char.ToLowerInvariant(name[0]) + name.Substring(1),
            2 => Words(name, '-'),
            3 => Words(name, '_'),
            _ => name,
        };

        // JumpHeight to jump-height; an acronym stays one word (UIScale to ui-scale).
        private static string Words(string name, char separator)
        {
            var text = new StringBuilder();
            for (var i = 0; i < name.Length; i++)
            {
                var c = name[i];
                if (char.IsUpper(c) && i > 0 && (char.IsLower(name[i - 1]) || (i + 1 < name.Length && char.IsLower(name[i + 1]) && char.IsUpper(name[i - 1]))))
                {
                    text.Append(separator);
                }

                text.Append(char.ToLowerInvariant(c));
            }

            return text.ToString();
        }

        private static int NamingPolicy(INamedTypeSymbol context)
        {
            var attribute = context.GetAttributes().FirstOrDefault(a => a.AttributeClass?.ToDisplayString() == "AmberIndex.Mapping.TokenNamingAttribute");
            return attribute is { ConstructorArguments.Length: 1 } && attribute.ConstructorArguments[0].Value is int policy ? policy : 0;
        }

        private static bool IsValidName(string name) =>
            name.Length > 0 && name[0] != '$' && name.IndexOfAny(['{', '}', '.']) < 0;

        private static bool Has(IReadOnlyList<AttributeData> attributes, string name) =>
            attributes.Any(a => a.AttributeClass?.Name == name && a.AttributeClass.ContainingNamespace?.ToDisplayString() == "AmberIndex.Mapping");

        private static string? Argument(IReadOnlyList<AttributeData> attributes, string name) =>
            attributes.FirstOrDefault(a => a.AttributeClass?.Name == name && a.AttributeClass.ContainingNamespace?.ToDisplayString() == "AmberIndex.Mapping") is { } attribute
                && attribute.ConstructorArguments.Length == 1 ? attribute.ConstructorArguments[0].Value as string : null;
    }
}
