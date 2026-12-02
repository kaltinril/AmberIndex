using System;
using System.Collections.Generic;
using System.Collections.Immutable;
using System.Globalization;
using System.Linq;
using System.Text;
using Microsoft.CodeAnalysis;
using Microsoft.CodeAnalysis.CSharp;

namespace AmberIndex.Generators.TokenMapping;

/// <summary>
/// Maps a context's types to token readers by the shared mapping rules (plan/done/phase-05-appendix/mapping-rules.md).
/// Generated code compiles at C# 9 (Unity) with nullable warnings as errors and uses no reflection; its reads go through
/// <c>TokenScope</c> and <c>TokenMappingCollector</c>, so that a mapping in which every member matches allocates nothing.
/// </summary>
internal static class TokenMappingAnalyzer
{
    public const string MappableAttribute = "AmberIndex.Mapping.TokenMappableAttribute";

    public const string Collector = "global::AmberIndex.Mapping.TokenMappingCollector";

    private const string Category = "AmberIndex.Generators";

    // As in Phase 05: the type graph has no cycles, so this only bounds what it can nest, under the document's 64 levels.
    private const int MaxDepth = 60;

    public static readonly SymbolDisplayFormat TypeFormat =
        SymbolDisplayFormat.FullyQualifiedFormat.AddMiscellaneousOptions(SymbolDisplayMiscellaneousOptions.IncludeNullableReferenceTypeModifier);

    private static readonly string[] ValueTypes =
    [
        "TokenDimension", "TokenDuration", "TokenColor", "TokenFontWeight", "TokenFontFamily", "TokenCubicBezier",
        "TokenStrokeStyle", "TokenBorder", "TokenTransition", "TokenShadow", "TokenGradient", "TokenTypography",
    ];

    private static readonly Dictionary<string, string> TypeOfValue = new(StringComparer.Ordinal)
    {
        ["TokenDimension"] = "dimension", ["TokenDuration"] = "duration", ["TokenColor"] = "color",
        ["TokenFontWeight"] = "fontWeight", ["TokenFontFamily"] = "fontFamily", ["TokenCubicBezier"] = "cubicBezier",
        ["TokenStrokeStyle"] = "strokeStyle", ["TokenBorder"] = "border", ["TokenTransition"] = "transition",
        ["TokenShadow"] = "shadow", ["TokenGradient"] = "gradient", ["TokenTypography"] = "typography",
    };

    public static readonly DiagnosticDescriptor Unsupported = new(
        "AMB0601", "Member type has no token mapping",
        "The member '{0}' has the type '{1}', which has no DTCG mapping to read; add [TokenConverter] or [TokenIgnore]",
        Category, DiagnosticSeverity.Error, isEnabledByDefault: true);

    public static readonly DiagnosticDescriptor NoOfficialType = new(
        "AMB0602", "Member type has no official DTCG type",
        "The member '{0}' has the type '{1}', which no official DTCG type holds; map it with [TokenType], [TokenConverter] or leave it out with [TokenIgnore]",
        Category, DiagnosticSeverity.Error, isEnabledByDefault: true);

    public static readonly DiagnosticDescriptor BadConverter = new(
        "AMB0603", "Converter cannot be used",
        "The converter '{0}' for member '{1}' must implement ITokenConverter<{2}, TValue> with TValue double or a DTCG value type, and have a public parameterless constructor",
        Category, DiagnosticSeverity.Error, isEnabledByDefault: true);

    public static readonly DiagnosticDescriptor Cycle = new(
        "AMB0604", "Type contains itself",
        "The member '{0}' makes the type '{1}' contain itself; a token document is a tree",
        Category, DiagnosticSeverity.Error, isEnabledByDefault: true);

    public static readonly DiagnosticDescriptor TooDeep = new(
        "AMB0605", "Mapping nests too deep",
        "The member '{0}' nests groups deeper than a token document allows",
        Category, DiagnosticSeverity.Error, isEnabledByDefault: true);

    public static readonly DiagnosticDescriptor InvalidName = new(
        "AMB0606", "Token name or path is not valid in DTCG",
        "The member '{0}' reads '{1}', which DTCG does not allow: each name is not empty, does not start with '$' and holds no '{{', '}}' or '.' (spec 5.1.1)",
        Category, DiagnosticSeverity.Error, isEnabledByDefault: true);

    public static readonly DiagnosticDescriptor Conflicting = new(
        "AMB0607", "Mapping attributes conflict",
        "The member '{0}' has [{1}] and [{2}], which cannot be used together",
        Category, DiagnosticSeverity.Error, isEnabledByDefault: true);

    public static readonly DiagnosticDescriptor DuplicateName = new(
        "AMB0608", "Two members read one token name",
        "The members '{0}' and '{1}' of '{2}' both read '{3}'",
        Category, DiagnosticSeverity.Error, isEnabledByDefault: true);

    public static readonly DiagnosticDescriptor TypeDoesNotFit = new(
        "AMB0609", "TokenType does not fit the member",
        "The member '{0}' of type '{1}' cannot be read from a '{2}' token",
        Category, DiagnosticSeverity.Error, isEnabledByDefault: true);

    public static readonly DiagnosticDescriptor NotCreatable = new(
        "AMB0610", "No constructor Create can use",
        "The type '{0}' has no public parameterless constructor and no public constructor whose parameters all match mapped members, so only Populate is generated for it",
        Category, DiagnosticSeverity.Warning, isEnabledByDefault: true);

    public static readonly DiagnosticDescriptor RequiredNotSet = new(
        "AMB0614", "Create cannot set a required member",
        "The type '{0}' has the required member '{1}', which is not mapped, so Create has no value to give it and only Populate is generated; map the member, or mark the constructor [SetsRequiredMembers]",
        Category, DiagnosticSeverity.Warning, isEnabledByDefault: true);

    public static TokenMappingModel Analyze(INamedTypeSymbol context, Compilation compilation)
    {
        var hintName = context.ToDisplayString().Replace('<', '_').Replace('>', '_') + ".TokenMapping.g.cs";
        var analysis = new Analysis(compilation, context);
        var roots = new List<Mapped>();
        var checks = new List<FileCheck>();
        foreach (var attribute in context.GetAttributes())
        {
            if (attribute.AttributeClass?.ToDisplayString() == MappableAttribute
                && attribute.ConstructorArguments.Length == 1 && attribute.ConstructorArguments[0].Value is INamedTypeSymbol type)
            {
                var location = attribute.ApplicationSyntaxReference?.GetSyntax().GetLocation() ?? context.Locations.FirstOrDefault();
                var mapped = analysis.Map(type, [], location);
                if (mapped is not null && roots.All(r => r != mapped))
                {
                    if (!mapped.CanCreate)
                    {
                        analysis.Warnings.Add(mapped.Constructor is null && !type.IsValueType
                            ? DiagnosticInfo.Create(NotCreatable, location, type.ToDisplayString())
                            : DiagnosticInfo.Create(RequiredNotSet, location, type.ToDisplayString(), mapped.UnsetRequired));
                    }

                    roots.Add(mapped);
                }

                if (mapped is not null && Named(attribute, "File") is { Length: > 0 } file)
                {
                    checks.Add(new FileCheck(file, Named(attribute, "BasePath") ?? string.Empty, analysis.IgnoreCase, Check(mapped), SourceSpot.Of(location)));
                }
            }
        }

        if (analysis.Diagnostics.Count > 0)
        {
            return new TokenMappingModel(new MappingOutput(hintName, null, analysis.Diagnostics.ToArray()), []);
        }

        return new TokenMappingModel(new MappingOutput(hintName, TokenMappingEmitter.Emit(context, roots, analysis), analysis.Warnings.ToArray()), checks.ToArray());
    }

    private static string? Named(AttributeData attribute, string name) =>
        attribute.NamedArguments.FirstOrDefault(a => a.Key == name).Value.Value as string;

    // The members as the file check sees them; the type graph has no cycles (AMB0604), so this ends.
    private static CheckMember[] Check(Mapped type) => type.Members.Select(m => new CheckMember(
        m.Display,
        m.Name,
        m.Alternative,
        m.AbsoluteGroup,
        m.Leaf?.Expected ?? (m.Group is not null ? FileCheck.Group : FileCheck.Dictionary),
        m.Group is { } group ? Check(group) : [],
        SourceSpot.Of(m.Symbol.Locations.FirstOrDefault()))).ToArray();

    public static string Literal(string text) => SymbolDisplay.FormatLiteral(text, quote: true);

    public static string Number(int value) => value.ToString(CultureInfo.InvariantCulture);

    /// <summary>One mapped group type: its members, and the reader and creator bodies emitted for it.</summary>
    internal sealed class Mapped
    {
        public Mapped(INamedTypeSymbol type, int index)
        {
            Type = type;
            Index = index;
            Name = type.ToDisplayString(TypeFormat);
        }

        public INamedTypeSymbol Type { get; }

        public string Name { get; }

        public string Reader => "__Read" + Number(Index);

        public string Creator => "__Create" + Number(Index);

        public string Shape => "__Shape" + Number(Index);

        public List<Member> Members { get; } = [];

        // Members of the whole tree below this type, each counted once with its group's members.
        public int Size { get; set; }

        // The constructor Create calls; null for a struct with none declared, or when no constructor fits.
        public IMethodSymbol? Constructor { get; set; }

        // A required member (C# 11) outside the mapping that the constructor does not set: Create would have to leave it
        // out of its object initializers, which the compiler refuses (CS9035). Null when there is none.
        public string? UnsetRequired { get; set; }

        public bool CanCreate => (Constructor is not null || Type.IsValueType) && UnsetRequired is null;

        public string ReaderBody { get; set; } = string.Empty;

        public string CreatorBody { get; set; } = string.Empty;

        private int Index { get; }
    }

    /// <summary>One mapped member and how it is read.</summary>
    internal sealed class Member
    {
        public Member(ISymbol symbol, ITypeSymbol type, string display)
        {
            Symbol = symbol;
            Type = type;
            Display = display;
        }

        public ISymbol Symbol { get; }

        public ITypeSymbol Type { get; }

        public string Display { get; }

        // The name read in the member's group; for an absolute path, its last name, read in AbsoluteGroup.
        public string Name { get; set; } = string.Empty;

        public string? Alternative { get; set; }

        public string? AbsoluteGroup { get; set; }

        // The token is required: [TokenRequired], or the C# required modifier (the author insists on a value, and only
        // the token can give one).
        public bool Required { get; set; }

        // The C# required modifier: the member must be set in every object initializer Create writes.
        public bool RequiredMember { get; set; }

        public int Offset { get; set; }

        public bool Settable { get; set; }

        public bool InitOnly { get; set; }

        public Leaf? Leaf { get; set; }

        public Mapped? Group { get; set; }

        public ITypeSymbol? DictionaryValue { get; set; }

        public Leaf? EntryLeaf { get; set; }

        public Mapped? EntryGroup { get; set; }
    }

    /// <summary>How one token converts to a CLR value: a condition that reads it into a variable, and the statements that take it.</summary>
    internal sealed class Leaf
    {
        public Leaf(Func<string, string, string, string, string, string> condition, Func<string, string> convert, string? converter = null, string? model = null)
        {
            Condition = condition;
            Convert = convert;
            Converter = converter;
            Model = model;
        }

        // The DTCG type the token must have (FileCheck.Any for a RawTokenValue), for the file check.
        public string Expected { get; set; } = FileCheck.Any;

        // (scope, name, ordinal, member, variable) to a condition that reads the token into the variable.
        public Func<string, string, string, string, string, string> Condition { get; }

        private Func<string, string> Convert { get; }

        private string? Converter { get; }

        private string? Model { get; }

        public void Take(Code code, string scope, string name, string ordinal, string member, string value, Func<string, string> assign)
        {
            if (Converter is null)
            {
                code.Line(assign(Convert(value)));
                return;
            }

            // A converter that throws is a conversion problem in the result, never an exception out of a reload.
            code.Line("var __ok = false;");
            code.Line("var __cv = default(" + Model + ");");
            code.Open("try");
            code.Line("__cv = " + Converter + ".FromToken(" + value + ");");
            code.Line("__ok = true;");
            code.Close();
            code.Open("catch (global::System.Exception __x)");
            code.Line("c.Failed(" + scope + ", " + name + ", " + ordinal + ", " + member + ", \"The converter failed: \" + __x.Message);");
            code.Close();
            code.Open("if (__ok)");
            code.Line(assign("__cv!"));
            code.Close();
        }
    }

    /// <summary>Indented statement text, LF only.</summary>
    internal sealed class Code
    {
        private readonly StringBuilder text = new();
        private int depth;

        public Code(int depth)
        {
            this.depth = depth;
        }

        public void Line(string line) => text.Append(' ', depth * 4).Append(line).Append('\n');

        public void Open(string head)
        {
            if (head.Length > 0)
            {
                Line(head);
            }

            Line("{");
            depth++;
        }

        public void Close()
        {
            depth--;
            Line("}");
        }

        public override string ToString() => text.ToString();
    }

    /// <summary>The mapping of one context: a reader and creator per group type, and the converters and enum checks they use.</summary>
    internal sealed class Analysis
    {
        private readonly Compilation compilation;
        private readonly Dictionary<ITypeSymbol, Mapped> mapped = new(SymbolEqualityComparer.Default);
        private readonly Dictionary<ITypeSymbol, string> converters = new(SymbolEqualityComparer.Default);
        private readonly Dictionary<ITypeSymbol, string> enums = new(SymbolEqualityComparer.Default);

        public Analysis(Compilation compilation, INamedTypeSymbol context)
        {
            this.compilation = compilation;
            Policy = MappingNames.Policy(context);
            IgnoreCase = context.GetAttributes().Any(a => a.AttributeClass?.ToDisplayString() == "AmberIndex.Mapping.TokenCaseInsensitiveAttribute");
        }

        public List<DiagnosticInfo> Diagnostics { get; } = [];

        public List<DiagnosticInfo> Warnings { get; } = [];

        public bool IgnoreCase { get; }

        // Group types in the order their mapping completed, so that a shape is declared after the shapes it holds.
        public List<Mapped> Completed { get; } = [];

        public IEnumerable<(string Field, string Type)> Converters => converters.Select(c => (c.Value, c.Key.ToDisplayString(SymbolDisplayFormat.FullyQualifiedFormat)));

        public IEnumerable<(string Method, INamedTypeSymbol Type)> Enums => enums.Select(e => (e.Value, (INamedTypeSymbol)e.Key));

        private int Policy { get; }

        public Mapped? Map(INamedTypeSymbol type, List<ITypeSymbol> path, Location? location)
        {
            if (mapped.TryGetValue(type, out var known))
            {
                return known;
            }

            var result = new Mapped(type, mapped.Count);
            mapped[type] = result;
            path.Add(type);
            var names = new Dictionary<string, ISymbol>(StringComparer.Ordinal);
            var before = Diagnostics.Count;
            foreach (var symbol in Members(type))
            {
                if (Member(type, symbol, path, names) is { } member)
                {
                    member.Offset = result.Size;
                    result.Size += 1 + (member.Group?.Size ?? 0);
                    result.Members.Add(member);
                }
            }

            path.RemoveAt(path.Count - 1);
            if (Diagnostics.Count > before)
            {
                return null;
            }

            result.Constructor = Constructor(type, result.Members);
            result.UnsetRequired = UnsetRequired(type, result);
            result.ReaderBody = ReaderBody(result);
            if (result.CanCreate)
            {
                result.CreatorBody = CreatorBody(result);
            }

            Completed.Add(result);
            return result;
        }

        // Public instance fields and properties with a public getter that hold a value (settable, init-only or auto
        // properties), base type members first; a computed property is never listed as unmatched.
        private static IEnumerable<ISymbol> Members(INamedTypeSymbol type)
        {
            foreach (var member in MappingMembers.Ordered(type))
            {
                if (member is IPropertySymbol { IsIndexer: false, GetMethod.DeclaredAccessibility: Accessibility.Public } property
                    && (property.SetMethod?.DeclaredAccessibility == Accessibility.Public || IsAutoProperty(property)))
                {
                    yield return member;
                }
                else if (member is IFieldSymbol { IsConst: false })
                {
                    yield return member;
                }
            }
        }

        // An auto property: one with a compiler-made backing field.
        private static bool IsAutoProperty(IPropertySymbol property) =>
            property.ContainingType.GetMembers().OfType<IFieldSymbol>().Any(field => SymbolEqualityComparer.Default.Equals(field.AssociatedSymbol, property));

        private Member? Member(INamedTypeSymbol owner, ISymbol symbol, List<ITypeSymbol> path, Dictionary<string, ISymbol> names)
        {
            var attributes = symbol.GetAttributes();
            var location = symbol.Locations.FirstOrDefault();
            if (Has(attributes, "TokenIgnoreAttribute"))
            {
                foreach (var other in new[] { "TokenName", "TokenPath", "TokenRequired", "TokenConverter", "TokenType" })
                {
                    if (Has(attributes, other + "Attribute"))
                    {
                        Diagnostics.Add(DiagnosticInfo.Create(Conflicting, location, symbol.Name, "TokenIgnore", other));
                        break;
                    }
                }

                return null;
            }

            var given = Argument(attributes, "TokenNameAttribute");
            var absolute = Argument(attributes, "TokenPathAttribute");
            if (given is not null && absolute is not null)
            {
                Diagnostics.Add(DiagnosticInfo.Create(Conflicting, location, symbol.Name, "TokenName", "TokenPath"));
                return null;
            }

            var type = symbol is IPropertySymbol property ? property.Type : ((IFieldSymbol)symbol).Type;
            var requiredMember = IsRequiredMember(symbol);
            var member = new Member(symbol, type, owner.Name + "." + symbol.Name)
            {
                Required = requiredMember || Has(attributes, "TokenRequiredAttribute"),
                RequiredMember = requiredMember,
                Settable = symbol is IPropertySymbol settable
                    ? settable.SetMethod is { DeclaredAccessibility: Accessibility.Public, IsInitOnly: false }
                    : !((IFieldSymbol)symbol).IsReadOnly,
                InitOnly = symbol is IPropertySymbol { SetMethod: { DeclaredAccessibility: Accessibility.Public, IsInitOnly: true } } || requiredMember,
            };

            if (absolute is not null)
            {
                if (absolute.Split('.').Any(name => !MappingNames.IsValid(name)))
                {
                    Diagnostics.Add(DiagnosticInfo.Create(InvalidName, location, symbol.Name, absolute));
                    return null;
                }

                var last = absolute.LastIndexOf('.');
                member.AbsoluteGroup = last < 0 ? string.Empty : absolute.Substring(0, last);
                member.Name = last < 0 ? absolute : absolute.Substring(last + 1);
            }
            else
            {
                member.Name = given ?? symbol.Name;
                var policyName = given is null ? MappingNames.Apply(Policy, symbol.Name) : member.Name;
                member.Alternative = policyName == member.Name ? null : policyName;
                if (!MappingNames.IsValid(member.Name))
                {
                    Diagnostics.Add(DiagnosticInfo.Create(InvalidName, location, symbol.Name, member.Name));
                    return null;
                }

                // Two members read one name when either name of one (given or declared, and the policy's) is a name of the other.
                foreach (var read in new[] { member.Name, member.Alternative })
                {
                    if (read is not null && names.TryGetValue(read, out var twin))
                    {
                        Diagnostics.Add(DiagnosticInfo.Create(DuplicateName, location, twin.Name, symbol.Name, owner.Name, read));
                        return null;
                    }
                }

                names[member.Name] = symbol;
                if (member.Alternative is not null)
                {
                    names[member.Alternative] = symbol;
                }
            }

            return Shape(member, attributes, path, location) ? member : null;
        }

        // Decides whether the member reads a token, a group or a dictionary; false after a diagnostic.
        private bool Shape(Member member, IReadOnlyList<AttributeData> attributes, List<ITypeSymbol> path, Location? location)
        {
            var tokenType = Argument(attributes, "TokenTypeAttribute");
            if (attributes.FirstOrDefault(a => a.AttributeClass?.Name == "TokenConverterAttribute") is { } converter)
            {
                member.Leaf = Converted(member, converter, tokenType, location);
                return member.Leaf is not null;
            }

            if (LeafOf(member.Symbol.Name, member.Type, tokenType, location, out var leaf))
            {
                member.Leaf = leaf;
                return leaf is not null;
            }

            if (tokenType is not null)
            {
                Diagnostics.Add(DiagnosticInfo.Create(TypeDoesNotFit, location, member.Symbol.Name, member.Type.ToDisplayString(), tokenType));
                return false;
            }

            if (DictionaryValue(member.Type) is { } entry)
            {
                member.DictionaryValue = entry;
                if (LeafOf(member.Symbol.Name, entry, null, location, out var entryLeaf))
                {
                    member.EntryLeaf = entryLeaf;
                    return entryLeaf is not null;
                }

                member.EntryGroup = GroupOf(member, entry, path, location);
                if (member.EntryGroup is { CanCreate: false })
                {
                    Diagnostics.Add(DiagnosticInfo.Create(Unsupported, location, member.Symbol.Name, member.Type.ToDisplayString()));
                    return false;
                }

                return member.EntryGroup is not null;
            }

            member.Group = GroupOf(member, member.Type, path, location);
            return member.Group is not null;
        }

        private Mapped? GroupOf(Member member, ITypeSymbol type, List<ITypeSymbol> path, Location? location)
        {
            if (type is INamedTypeSymbol { TypeKind: TypeKind.Class or TypeKind.Struct } named && IsGroupType(named))
            {
                var group = (INamedTypeSymbol)named.WithNullableAnnotation(NullableAnnotation.NotAnnotated);
                if (path.Contains(group, SymbolEqualityComparer.Default))
                {
                    Diagnostics.Add(DiagnosticInfo.Create(Cycle, location, member.Symbol.Name, group.ToDisplayString()));
                    return null;
                }

                if (path.Count > MaxDepth)
                {
                    Diagnostics.Add(DiagnosticInfo.Create(TooDeep, location, member.Symbol.Name));
                    return null;
                }

                return Map(group, path, location);
            }

            Diagnostics.Add(DiagnosticInfo.Create(Unsupported, location, member.Symbol.Name, type.ToDisplayString()));
            return null;
        }

        // True when the type reads from one token; leaf is null after a diagnostic.
        private bool LeafOf(string memberName, ITypeSymbol type, string? tokenType, Location? location, out Leaf? leaf)
        {
            leaf = null;
            if (type is INamedTypeSymbol { OriginalDefinition.SpecialType: SpecialType.System_Nullable_T } nullable)
            {
                return LeafOf(memberName, nullable.TypeArguments[0], tokenType, location, out leaf);
            }

            if (Natural(type) is { } natural)
            {
                if (tokenType is not null && tokenType != natural.Type)
                {
                    Diagnostics.Add(DiagnosticInfo.Create(TypeDoesNotFit, location, memberName, type.ToDisplayString(), tokenType));
                    return true;
                }

                leaf = natural.Leaf;
                leaf.Expected = natural.Type == "raw" ? FileCheck.Any : natural.Type;
                return true;
            }

            if (type.SpecialType == SpecialType.System_String && tokenType == "fontFamily")
            {
                leaf = new Leaf(Call("ReadFontName"), v => v) { Expected = "fontFamily" };
                return true;
            }

            if (type.SpecialType is SpecialType.System_Boolean or SpecialType.System_String or SpecialType.System_Char)
            {
                Diagnostics.Add(tokenType is null
                    ? DiagnosticInfo.Create(NoOfficialType, location, memberName, type.ToDisplayString())
                    : DiagnosticInfo.Create(TypeDoesNotFit, location, memberName, type.ToDisplayString(), tokenType));
                return true;
            }

            return false;
        }

        // The DTCG type and read of a type the rules map to one token directly.
        private (string Type, Leaf Leaf)? Natural(ITypeSymbol type)
        {
            switch (type.SpecialType)
            {
                case SpecialType.System_Double:
                    return ("number", new Leaf(Call("ReadNumber"), v => v));
                case SpecialType.System_Single:
                    // The float the token's text rounds to, as GetSingle reads it, never the double rounded again.
                    return ("number", new Leaf(Call("ReadSingle"), v => v));
                case SpecialType.System_Decimal:
                    // The largest double below 2^96; a decimal holds less than 2^96.
                    return ("number", new Leaf(Within("79228162514264328797450928128d", "decimal"), v => "(decimal)" + v));
                case SpecialType.System_Int64:
                    // Read from the token's digits: a double holds integers exactly only up to 2^53.
                    return ("number", new Leaf(Call("ReadInt64"), v => v));
                case SpecialType.System_UInt64:
                    return ("number", new Leaf(Call("ReadUInt64"), v => v));
                case SpecialType.System_SByte or SpecialType.System_Byte or SpecialType.System_Int16 or SpecialType.System_UInt16
                    or SpecialType.System_Int32 or SpecialType.System_UInt32:
                    var keyword = type.ToDisplayString();
                    return ("number", new Leaf(Whole(type.SpecialType, keyword), v => "(" + keyword + ")" + v));
            }

            if (type is INamedTypeSymbol { TypeKind: TypeKind.Enum, EnumUnderlyingType: { } underlying } enumType)
            {
                if (!enums.TryGetValue(enumType, out var check))
                {
                    check = "__Enum" + Number(enums.Count);
                    enums[enumType] = check;
                }

                var whole = Whole(underlying.SpecialType, enumType.ToDisplayString());
                var cast = "(" + enumType.ToDisplayString(TypeFormat) + ")(" + underlying.ToDisplayString() + ")";
                return ("number", new Leaf((s, n, o, m, v) => whole(s, n, o, m, v) + " && " + check + "(ref c, " + s + ", " + n + ", " + o + ", " + m + ", " + v + ")", v => cast + v));
            }

            if (type.ToDisplayString() == "System.TimeSpan")
            {
                return ("duration", new Leaf(Call("ReadTimeSpan"), v => v));
            }

            if (type.ContainingNamespace?.ToDisplayString() == "AmberIndex" && type.Name == "RawTokenValue")
            {
                return ("raw", new Leaf(Call("ReadRaw"), v => v));
            }

            if (IsValueType(type))
            {
                return (TypeOfValue[type.Name], new Leaf(Call("Read<" + type.ToDisplayString(SymbolDisplayFormat.FullyQualifiedFormat) + ">"), v => v));
            }

            return null;

            static Func<string, string, string, string, string, string> Within(string limit, string name) =>
                (s, n, o, m, v) => Call("ReadNumber")(s, n, o, m, v) + " && c.Within(" + s + ", " + n + ", " + o + ", " + m + ", " + v + ", " + limit + ", \"" + name + "\")";

            static Func<string, string, string, string, string, string> Whole(SpecialType integer, string name)
            {
                var (min, max) = Range(integer);
                return (s, n, o, m, v) => Call("ReadNumber")(s, n, o, m, v) + " && c.Whole(" + s + ", " + n + ", " + o + ", " + m + ", " + v + ", " + min + ", " + max + ", " + Literal(name) + ")";
            }
        }

        private static Func<string, string, string, string, string, string> Call(string method) =>
            (s, n, o, m, v) => "c." + method + "(" + s + ", " + n + ", " + o + ", " + m + ", out var " + v + ")";

        private static (string Min, string MaxExclusive) Range(SpecialType type) => type switch
        {
            SpecialType.System_SByte => ("-128d", "128d"),
            SpecialType.System_Byte => ("0d", "256d"),
            SpecialType.System_Int16 => ("-32768d", "32768d"),
            SpecialType.System_UInt16 => ("0d", "65536d"),
            SpecialType.System_Int32 => ("-2147483648d", "2147483648d"),
            SpecialType.System_UInt32 => ("0d", "4294967296d"),
            SpecialType.System_Int64 => ("-9223372036854775808d", "9223372036854775808d"),
            _ => ("0d", "18446744073709551616d"),
        };

        private Leaf? Converted(Member member, AttributeData attribute, string? tokenType, Location? location)
        {
            var converter = attribute.ConstructorArguments.Length == 1 ? attribute.ConstructorArguments[0].Value as INamedTypeSymbol : null;
            var face = converter?.AllInterfaces.FirstOrDefault(i =>
                i.OriginalDefinition.ToDisplayString() == "AmberIndex.Mapping.ITokenConverter<TModel, TValue>"
                && SymbolEqualityComparer.Default.Equals(i.TypeArguments[0], member.Type));
            var usable = converter is not null && face is not null && !converter.IsAbstract
                && converter.InstanceConstructors.Any(c => c.Parameters.Length == 0 && c.DeclaredAccessibility == Accessibility.Public)
                && (face.TypeArguments[1].SpecialType == SpecialType.System_Double || IsValueType(face.TypeArguments[1]));
            if (!usable)
            {
                Diagnostics.Add(DiagnosticInfo.Create(BadConverter, location, converter?.ToDisplayString() ?? "?", member.Symbol.Name, member.Type.ToDisplayString()));
                return null;
            }

            if (!converters.TryGetValue(converter!, out var field))
            {
                // Not "__converter": a context that is also [TokenSerializable] gets the object-to-token part's fields of that name.
                field = "__readConverter" + Number(converters.Count);
                converters[converter!] = field;
            }

            var value = face!.TypeArguments[1];
            var expected = value.SpecialType == SpecialType.System_Double ? "number" : TypeOfValue[value.Name];

            // The converter's TValue gives the token's type; a [TokenType] beside it must name the same one.
            if (tokenType is not null && tokenType != expected)
            {
                Diagnostics.Add(DiagnosticInfo.Create(TypeDoesNotFit, location, member.Symbol.Name, member.Type.ToDisplayString(), tokenType));
                return null;
            }

            var read = value.SpecialType == SpecialType.System_Double ? "ReadNumber" : "Read<" + value.ToDisplayString(SymbolDisplayFormat.FullyQualifiedFormat) + ">";
            return new Leaf(Call(read), v => v, field, member.Type.ToDisplayString(TypeFormat))
            {
                Expected = expected,
            };
        }

        // The constructor Create uses: a public parameterless one, else, for a class, the public one with the most
        // parameters that all match mapped members by name (ignoring case, as record parameters do) and type. A struct
        // always has a parameterless constructor (Roslyn lists one even when none is declared) and never uses a
        // parameterized one; AmberIndex.Reflection's ObjectReader applies the same rule to runtime types.
        private static IMethodSymbol? Constructor(INamedTypeSymbol type, List<Member> members)
        {
            if (type.IsAbstract)
            {
                return null;
            }

            var constructors = type.InstanceConstructors.Where(c => c.DeclaredAccessibility == Accessibility.Public).ToList();
            return constructors.FirstOrDefault(c => c.Parameters.Length == 0)
                ?? (type.IsValueType ? null : constructors
                    .Where(c => c.Parameters.All(p => MemberFor(p, members) is not null))
                    .OrderByDescending(c => c.Parameters.Length)
                    .FirstOrDefault());
        }

        // The first required member (C# 11) that is not mapped, unless the constructor carries [SetsRequiredMembers], in
        // which case the compiler asks for none of them. Matched by name: an override of a required member is required too.
        private static string? UnsetRequired(INamedTypeSymbol type, Mapped mapped)
        {
            if (mapped.Constructor is { } constructor
                && constructor.GetAttributes().Any(a => a.AttributeClass?.ToDisplayString() == "System.Diagnostics.CodeAnalysis.SetsRequiredMembersAttribute"))
            {
                return null;
            }

            for (var current = type; current is not null; current = current.BaseType)
            {
                foreach (var member in current.GetMembers())
                {
                    if (!member.IsStatic && IsRequiredMember(member) && mapped.Members.All(m => m.Symbol.Name != member.Name))
                    {
                        return member.Name;
                    }
                }
            }

            return null;
        }

        private static Member? MemberFor(IParameterSymbol parameter, List<Member> members) =>
            members.FirstOrDefault(m => string.Equals(m.Symbol.Name, parameter.Name, StringComparison.OrdinalIgnoreCase)
                && SymbolEqualityComparer.Default.Equals(m.Type.WithNullableAnnotation(NullableAnnotation.None), parameter.Type.WithNullableAnnotation(NullableAnnotation.None)));

        private string ReaderBody(Mapped type)
        {
            var code = new Code(1);
            foreach (var member in type.Members)
            {
                ReadMember(code, member, "target", local: null, flag: false);
            }

            return code.ToString();
        }

        // Constructor parameters and init members are read into locals first, then passed to the constructor and its
        // initializer; the other members are read into the new object.
        private string CreatorBody(Mapped type)
        {
            var code = new Code(1);
            var parameters = type.Constructor?.Parameters ?? ImmutableArray<IParameterSymbol>.Empty;
            var byParameter = parameters.Select(p => MemberFor(p, type.Members)!).ToList();
            var locals = new Dictionary<Member, string>();
            foreach (var member in type.Members)
            {
                if (member.InitOnly || byParameter.Contains(member))
                {
                    var local = "__a" + Number(locals.Count);
                    locals[member] = local;
                    code.Line("var " + local + " = default(" + member.Type.ToDisplayString(TypeFormat) + ")!;");
                    if (!byParameter.Contains(member))
                    {
                        code.Line("var " + local + "h = false;");
                    }
                }
            }

            foreach (var member in type.Members)
            {
                if (locals.TryGetValue(member, out var local))
                {
                    ReadMember(code, member, "value", local, flag: !byParameter.Contains(member));
                }
            }

            if (locals.Count == 0)
            {
                code.Line("var value = new " + type.Name + "();");
                code.Line(type.Reader + "(" + (type.Type.IsValueType ? "ref " : string.Empty) + "value, set, scope, at, ref c);");
                code.Line("return value;");
                return code.ToString();
            }

            // The object initializer: each init member from its token, else from a plain construction (__defaults), which
            // keeps what the constructor and initializers give it; and each required member, which the compiler demands in
            // every initializer (CS9035), from its token, else its default (there is no value to keep: __defaults has to set
            // it too), or the constructor's argument when it took it.
            var arguments = string.Join(", ", byParameter.Select(m => locals[m]));
            var inits = new List<string>();
            var requireds = new List<string>();
            var needsDefaults = false;
            foreach (var member in type.Members)
            {
                if (!locals.TryGetValue(member, out var local))
                {
                    continue;
                }

                var name = member.Symbol.Name;
                if (byParameter.Contains(member))
                {
                    if (member.RequiredMember)
                    {
                        inits.Add(name + " = " + local);
                        requireds.Add(name + " = " + local);
                    }
                }
                else if (member.RequiredMember)
                {
                    var fallback = "default(" + member.Type.ToDisplayString(TypeFormat) + ")!";
                    inits.Add(name + " = " + local + "h ? " + local + " : " + fallback);
                    requireds.Add(name + " = " + fallback);
                }
                else
                {
                    inits.Add(name + " = " + local + "h ? " + local + " : __defaults." + name);
                    needsDefaults = true;
                }
            }

            if (needsDefaults)
            {
                Construct(code, "__defaults", type, arguments, requireds);
            }

            Construct(code, "value", type, arguments, inits);

            foreach (var member in type.Members)
            {
                if (!locals.ContainsKey(member))
                {
                    ReadMember(code, member, "value", local: null, flag: false);
                }
            }

            code.Line("return value;");
            return code.ToString();
        }

        private static void Construct(Code code, string variable, Mapped type, string arguments, List<string> initializer)
        {
            if (initializer.Count == 0)
            {
                code.Line("var " + variable + " = new " + type.Name + "(" + arguments + ");");
                return;
            }

            code.Line("var " + variable + " = new " + type.Name + "(" + arguments + ")");
            code.Line("{");
            foreach (var entry in initializer)
            {
                code.Line("    " + entry + ",");
            }

            code.Line("};");
        }

        // The statements that read one member into target.Member, or into a constructor local when local is set (with a
        // flag saying it was read, for an init member).
        private void ReadMember(Code code, Member member, string target, string? local, bool flag)
        {
            var ordinal = member.Offset == 0 ? "at" : "at + " + Number(member.Offset);
            var display = Literal(member.Display);
            var access = target + "." + member.Symbol.Name;
            var writable = local is not null || member.Settable;
            var unmatched = "c.Unmatched(" + ordinal + ", " + display + ");";
            Func<string, string> assign = local is null ? e => access + " = " + e + ";" : e => local + " = " + e + ";" + (flag ? " " + local + "h = true;" : string.Empty);
            var scope = "scope";
            code.Open(string.Empty);
            if (member.AbsoluteGroup is not null)
            {
                code.Line("var __s = set.Scope(" + Literal(member.AbsoluteGroup) + ");");
                scope = "__s";
            }

            var find = "c.Find(" + scope + ", " + Literal(member.Name) + ", " + (member.Alternative is null ? "null" : Literal(member.Alternative)) + ", "
                + (IgnoreCase && member.AbsoluteGroup is null ? "true" : "false") + ", " + (member.Required ? "true" : "false") + ", " + ordinal + ", " + display + ", out var __n)";
            if (member.Leaf is { } leaf)
            {
                if (!writable)
                {
                    code.Open("if (" + find + ")");
                    code.Line(unmatched);
                }
                else
                {
                    code.Open("if (" + find + " && " + leaf.Condition(scope, "__n", ordinal, display, "__v") + ")");
                    leaf.Take(code, scope, "__n", ordinal, display, "__v", assign);
                }

                code.Close();
            }
            else if (member.Group is { } group)
            {
                var inner = "at + " + Number(member.Offset + 1);
                var create = group.Creator + "(set, __g, " + inner + ", ref c)";
                code.Open("if (" + find + " && c.Group(" + scope + ", __n, " + ordinal + ", " + display + ", out var __g))");
                if (local is not null)
                {
                    code.Line(group.CanCreate ? assign(create) : unmatched);
                }
                else if (group.Type.IsValueType)
                {
                    if (member.Settable)
                    {
                        code.Line("var __o = " + access + ";");
                        code.Line(group.Reader + "(ref __o, set, __g, " + inner + ", ref c);");
                        code.Line(assign("__o"));
                    }
                    else
                    {
                        code.Line(unmatched);
                    }
                }
                else
                {
                    code.Line("var __o = " + access + ";");
                    code.Open("if (__o is null)");
                    code.Line(member.Settable && group.CanCreate ? assign(create) : unmatched);
                    code.Close();
                    code.Open("else");
                    code.Line(group.Reader + "(__o, set, __g, " + inner + ", ref c);");
                    code.Close();
                }

                code.Close();
            }
            else
            {
                var dictionary = "new global::System.Collections.Generic.Dictionary<string, " + member.DictionaryValue!.ToDisplayString(TypeFormat) + ">()";
                var readOnly = member.Type.OriginalDefinition.ToDisplayString() == "System.Collections.Generic.IReadOnlyDictionary<TKey, TValue>";
                code.Open("if (" + find + " && c.Group(" + scope + ", __n, " + ordinal + ", " + display + ", out var __g))");
                if (!writable)
                {
                    code.Line(unmatched);
                }
                else if (local is not null || readOnly)
                {
                    // A read-only dictionary cannot take entries, so it is replaced by one holding the group's entries.
                    code.Line("var __d = " + dictionary + ";");
                    Fill(code, member, "__d", display);
                    code.Line(assign("__d"));
                }
                else
                {
                    code.Line("var __d = " + access + ";");
                    code.Open("if (__d is null)");
                    code.Line("__d = " + dictionary + ";");
                    code.Line(assign("__d"));
                    code.Close();
                    Fill(code, member, "__d", display);
                }

                code.Close();
            }

            code.Close();
        }

        // Each entry of the group into the dictionary; an entry has no member ordinal, so a problem with it is reported only.
        private static void Fill(Code code, Member member, string dictionary, string display)
        {
            code.Open("foreach (var __e in __g.GetNames())");
            if (member.EntryLeaf is { } leaf)
            {
                code.Open("if (" + leaf.Condition("__g", "__e", "-1", display, "__w") + ")");
                leaf.Take(code, "__g", "__e", "-1", display, "__w", e => dictionary + "[__e] = " + e + ";");
            }
            else
            {
                code.Open("if (c.Group(__g, __e, -1, " + display + ", out var __eg))");
                code.Line(dictionary + "[__e] = " + member.EntryGroup!.Creator + "(set, __eg, int.MinValue, ref c);");
            }

            code.Close();
            code.Close();
        }

        private static bool IsRequiredMember(ISymbol symbol)
        {
#if ROSLYN38
            return false;
#else
            return symbol is IPropertySymbol { IsRequired: true } or IFieldSymbol { IsRequired: true };
#endif
        }

        // The value type of a string-keyed dictionary, or null.
        private static ITypeSymbol? DictionaryValue(ITypeSymbol type) =>
            type is INamedTypeSymbol named
            && named.OriginalDefinition.ToDisplayString() is "System.Collections.Generic.IDictionary<TKey, TValue>"
                or "System.Collections.Generic.IReadOnlyDictionary<TKey, TValue>" or "System.Collections.Generic.Dictionary<TKey, TValue>"
            && named.TypeArguments[0].SpecialType == SpecialType.System_String
                ? named.TypeArguments[1]
                : null;

        private static bool IsValueType(ITypeSymbol type) =>
            type.ContainingNamespace?.ToDisplayString() == "AmberIndex" && Array.IndexOf(ValueTypes, type.Name) >= 0;

        // A class or struct read as a group: not a collection, not a delegate, not a framework or AmberIndex type.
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

        private static bool Has(IReadOnlyList<AttributeData> attributes, string name) =>
            attributes.Any(a => a.AttributeClass?.Name == name && a.AttributeClass.ContainingNamespace?.ToDisplayString() == "AmberIndex.Mapping");

        private static string? Argument(IReadOnlyList<AttributeData> attributes, string name) =>
            attributes.FirstOrDefault(a => a.AttributeClass?.Name == name && a.AttributeClass.ContainingNamespace?.ToDisplayString() == "AmberIndex.Mapping") is { } attribute
                && attribute.ConstructorArguments.Length == 1 ? attribute.ConstructorArguments[0].Value as string : null;
    }
}
