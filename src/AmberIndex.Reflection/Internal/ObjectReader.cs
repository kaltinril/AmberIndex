using System;
using System.Collections.Generic;
using System.Diagnostics.CodeAnalysis;
using System.Linq;
using System.Reflection;
using AmberIndex.Mapping;

namespace AmberIndex.Reflection.Internal;

/// <summary>
/// Token to class by reflection: the reader and creator the Phase 06 generator emits for a type (TokenMappingAnalyzer and
/// TokenMappingEmitter), built once per type from its runtime members. Every read and check goes through the core's
/// <see cref="TokenScope"/> and <see cref="TokenMappingCollector"/>, with the same member ordinals and shapes, so both
/// routes give the same values and the same <see cref="TokenMappingResult"/>. A type the generator would reject throws
/// its diagnostics instead.
/// </summary>
[RequiresUnreferencedCode(TokenReflectionContext.Unreferenced)]
[RequiresDynamicCode(TokenReflectionContext.Dynamic)]
internal sealed class ObjectReader
{
    // The largest double below 2^96; a decimal holds less than 2^96.
    private const double DecimalLimit = 79228162514264328797450928128d;

    private readonly TokenNamingPolicy policy;
    private readonly bool ignoreCase;
    private readonly ConverterCache converters;
    private readonly object gate = new();
    private readonly Dictionary<Type, ReadType> types = [];
    private readonly Dictionary<Type, string> failures = [];

    public ObjectReader(TokenNamingPolicy policy, bool ignoreCase, ConverterCache converters)
    {
        this.policy = policy;
        this.ignoreCase = ignoreCase;
        this.converters = converters;
    }

    /// <summary>Reads one token into a CLR value; false (with the problem reported) when it does not convert.</summary>
    internal delegate bool LeafRead(ref TokenMappingCollector c, TokenScope scope, string name, int ordinal, string member, out object? value);

    /// <summary>The reader for a root type, analyzed on first use.</summary>
    public ReadType For(Type root)
    {
        lock (gate)
        {
            if (types.TryGetValue(root, out var known))
            {
                return known;
            }

            if (failures.TryGetValue(root, out var message))
            {
                throw new InvalidOperationException(message);
            }

            var analysis = new Analysis(this);
            var mapped = analysis.Map(root, []);
            if (analysis.Problems.Count > 0 || mapped is null)
            {
                var error = analysis.Problems.ToException(root);
                failures[root] = error.Message;
                throw error;
            }

            foreach (var pair in analysis.Added)
            {
                types[pair.Key] = pair.Value;
            }

            return mapped;
        }
    }

    /// <summary>Reads a type's members into <paramref name="target"/> (a boxed struct is changed in place), as a generated <c>__Read</c> does.</summary>
    public void Read(ReadType type, object target, TokenSet set, TokenScope scope, int at, ref TokenMappingCollector c)
    {
        foreach (var member in type.Members)
        {
            ReadInto(ref c, set, member, scope, at, target, local: null, flag: false);
        }
    }

    /// <summary>
    /// Creates a type, as a generated <c>__Create</c> does: constructor parameters and init members are read first, then
    /// passed to the constructor and its initializer; the other members are read into the new object.
    /// </summary>
    public object Create(ReadType type, TokenSet set, TokenScope scope, int at, ref TokenMappingCollector c)
    {
        var locals = new Dictionary<ReadMember, Local>();
        foreach (var member in type.Members)
        {
            if (member.InitOnly || type.ByParameter.Contains(member))
            {
                locals[member] = new Local(MappingRules.Default(member.Type));
            }
        }

        foreach (var member in type.Members)
        {
            if (locals.TryGetValue(member, out var local))
            {
                ReadInto(ref c, set, member, scope, at, target: null, local, flag: !type.ByParameter.Contains(member));
            }
        }

        object value;
        if (locals.Count == 0)
        {
            value = MappingRules.New(type.Type, type.Constructor);
            Read(type, value, set, scope, at, ref c);
            return value;
        }

        var arguments = type.ByParameter.Select(m => locals[m].Value).ToArray();
        // A required member is set after construction even when the constructor took it, as generated code must set it in
        // the initializer: its token's value stands, not what the constructor made of it.
        var inits = type.Members.Where(m => locals.ContainsKey(m) && (!type.ByParameter.Contains(m) || m.RequiredMember)).ToList();
        value = Construct(type, arguments);
        if (inits.Count > 0)
        {
            // An init member with no token keeps what the constructor and initializers give it; a required member (C# 11)
            // with none gets its default, as generated code gives it (the compiler makes that code set every required
            // member in each initializer, so there is no value to keep).
            var defaults = inits.Any(init => !init.RequiredMember) ? Construct(type, arguments) : null;
            foreach (var init in inits)
            {
                var local = locals[init];
                MappingRules.Set(init.Symbol, value, local.Has || type.ByParameter.Contains(init) ? local.Value : init.RequiredMember ? MappingRules.Default(init.Type) : MappingRules.Get(init.Symbol, defaults!));
            }
        }

        foreach (var member in type.Members)
        {
            if (!locals.ContainsKey(member))
            {
                ReadInto(ref c, set, member, scope, at, value, local: null, flag: false);
            }
        }

        return value;
    }

    private static object Construct(ReadType type, object?[] arguments) =>
        type.Constructor is null ? Activator.CreateInstance(type.Type)! : MappingRules.Invoke(type.Constructor, null, arguments)!;

    // One member into target.Member, or into a constructor local when local is set (flagged as read, for an init member).
    private void ReadInto(ref TokenMappingCollector c, TokenSet set, ReadMember member, TokenScope scope, int at, object? target, Local? local, bool flag)
    {
        var ordinal = at + member.Offset;
        var display = member.Display;
        var writable = local is not null || member.Settable;
        Action<object?> assign = local is null
            ? value => MappingRules.Set(member.Symbol, target!, value)
            : value =>
            {
                local.Value = value;
                local.Has |= flag;
            };
        if (member.AbsoluteGroup is not null)
        {
            scope = set.Scope(member.AbsoluteGroup);
        }

        var found = c.Find(scope, member.Name, member.Alternative, ignoreCase && member.AbsoluteGroup is null, member.Required, ordinal, display, out var name);
        if (member.Leaf is { } leaf)
        {
            if (!writable)
            {
                if (found)
                {
                    c.Unmatched(ordinal, display);
                }
            }
            else if (found && leaf.Read(ref c, scope, name, ordinal, display, out var value))
            {
                leaf.Take(ref c, scope, name, ordinal, display, value, assign);
            }

            return;
        }

        if (!found || !c.Group(scope, name, ordinal, display, out var group))
        {
            return;
        }

        if (member.Group is { } groupType)
        {
            var inner = at + member.Offset + 1;
            if (local is not null)
            {
                if (groupType.CanCreate)
                {
                    assign(Create(groupType, set, group, inner, ref c));
                }
                else
                {
                    c.Unmatched(ordinal, display);
                }
            }
            else if (groupType.Type.IsValueType)
            {
                if (member.Settable)
                {
                    var boxed = MappingRules.Get(member.Symbol, target!)!;
                    Read(groupType, boxed, set, group, inner, ref c);
                    assign(boxed);
                }
                else
                {
                    c.Unmatched(ordinal, display);
                }
            }
            else if (MappingRules.Get(member.Symbol, target!) is { } existing)
            {
                Read(groupType, existing, set, group, inner, ref c);
            }
            else if (member.Settable && groupType.CanCreate)
            {
                assign(Create(groupType, set, group, inner, ref c));
            }
            else
            {
                c.Unmatched(ordinal, display);
            }

            return;
        }

        if (!writable)
        {
            c.Unmatched(ordinal, display);
        }
        else if (local is not null || member.ReadOnlyDictionary)
        {
            // A read-only dictionary cannot take entries, so it is replaced by one holding the group's entries.
            var dictionary = Activator.CreateInstance(member.NewDictionary!)!;
            Fill(ref c, set, member, group, dictionary);
            assign(dictionary);
        }
        else
        {
            var dictionary = MappingRules.Get(member.Symbol, target!);
            if (dictionary is null)
            {
                dictionary = Activator.CreateInstance(member.NewDictionary!)!;
                assign(dictionary);
            }

            Fill(ref c, set, member, group, dictionary);
        }
    }

    // Each entry of the group into the dictionary; an entry has no member ordinal, so a problem with it is reported only.
    private void Fill(ref TokenMappingCollector c, TokenSet set, ReadMember member, TokenScope group, object dictionary)
    {
        var indexer = member.Indexer!;
        foreach (var entry in group.GetNames())
        {
            if (member.EntryLeaf is { } leaf)
            {
                if (leaf.Read(ref c, group, entry, -1, member.Display, out var value))
                {
                    leaf.Take(ref c, group, entry, -1, member.Display, value, v => MappingRules.Invoke(indexer, dictionary, [entry, v]));
                }
            }
            else if (c.Group(group, entry, -1, member.Display, out var entryGroup))
            {
                MappingRules.Invoke(indexer, dictionary, [entry, Create(member.EntryGroup!, set, entryGroup, int.MinValue, ref c)]);
            }
        }
    }

    /// <summary>One mapped group type: its members, its shape and the constructor a creation uses.</summary>
    internal sealed class ReadType
    {
        public ReadType(Type type)
        {
            Type = type;
        }

        public Type Type { get; }

        public List<ReadMember> Members { get; } = [];

        // Members of the whole tree below this type, each counted once with its group's members.
        public int Size { get; set; }

        // The constructor a creation calls; null for a struct's default value (or when none fits, with CanCreate false).
        public ConstructorInfo? Constructor { get; set; }

        // Why the type cannot be created, as the generator's warning (AMB0610, AMB0614) says it; null when it can.
        public string? CreateProblem { get; set; }

        public bool CanCreate => CreateProblem is null;

        // The member each constructor parameter takes, in parameter order.
        public List<ReadMember> ByParameter { get; set; } = [];

        public TokenMappingShape Shape { get; set; } = null!;
    }

    /// <summary>One mapped member and how it is read.</summary>
    internal sealed class ReadMember
    {
        public ReadMember(MemberInfo symbol, Type type, string display)
        {
            Symbol = symbol;
            Type = type;
            Display = display;
        }

        public MemberInfo Symbol { get; }

        public Type Type { get; }

        public string Display { get; }

        // The name read in the member's group; for an absolute path, its last name, read in AbsoluteGroup.
        public string Name { get; set; } = string.Empty;

        public string? Alternative { get; set; }

        public string? AbsoluteGroup { get; set; }

        // The token is required: [TokenRequired], or the C# required modifier (the author insists on a value, and only
        // the token can give one).
        public bool Required { get; set; }

        // The C# required modifier: Create sets the member in its initializer, as generated code must.
        public bool RequiredMember { get; set; }

        public int Offset { get; set; }

        public bool Settable { get; set; }

        public bool InitOnly { get; set; }

        public Leaf? Leaf { get; set; }

        public ReadType? Group { get; set; }

        public Leaf? EntryLeaf { get; set; }

        public ReadType? EntryGroup { get; set; }

        public bool ReadOnlyDictionary { get; set; }

        // For a dictionary member: the Dictionary<string, TValue> a read creates, and the IDictionary<string, TValue> indexer setter.
        public Type? NewDictionary { get; set; }

        public MethodInfo? Indexer { get; set; }
    }

    /// <summary>How one token converts to a CLR value: a read, and a converter's FromToken when there is one.</summary>
    [RequiresUnreferencedCode(TokenReflectionContext.Unreferenced)]
    [RequiresDynamicCode(TokenReflectionContext.Dynamic)]
    internal sealed class Leaf
    {
        private readonly object? converter;
        private readonly MethodInfo? fromToken;

        public Leaf(LeafRead read, object? converter = null, MethodInfo? fromToken = null)
        {
            Read = read;
            this.converter = converter;
            this.fromToken = fromToken;
        }

        public LeafRead Read { get; }

        public void Take(ref TokenMappingCollector c, TokenScope scope, string name, int ordinal, string member, object? value, Action<object?> assign)
        {
            if (fromToken is null)
            {
                assign(value);
                return;
            }

            object? converted;
            try
            {
                converted = MappingRules.Invoke(fromToken, converter, [value]);
            }
            catch (Exception exception)
            {
                // A converter that throws is a conversion problem in the result, never an exception out of a reload.
                c.Failed(scope, name, ordinal, member, "The converter failed: " + exception.Message);
                return;
            }

            assign(converted);
        }
    }

    /// <summary>A constructor parameter or init member read before the object exists.</summary>
    private sealed class Local
    {
        public Local(object? value)
        {
            Value = value;
        }

        public object? Value { get; set; }

        public bool Has { get; set; }
    }

    /// <summary>The mapping of one root type, as the generator's Analysis: a reader per group type, and the problems found.</summary>
    [RequiresUnreferencedCode(TokenReflectionContext.Unreferenced)]
    [RequiresDynamicCode(TokenReflectionContext.Dynamic)]
    private sealed class Analysis
    {
        private readonly ObjectReader owner;

        public Analysis(ObjectReader owner)
        {
            this.owner = owner;
        }

        public MappingProblems Problems { get; } = new();

        public Dictionary<Type, ReadType> Added { get; } = [];

        public ReadType? Map(Type type, List<Type> path)
        {
            if (owner.types.TryGetValue(type, out var known) || Added.TryGetValue(type, out known))
            {
                return known;
            }

            var result = new ReadType(type);
            Added[type] = result;
            path.Add(type);
            var names = new Dictionary<string, MemberInfo>(StringComparer.Ordinal);
            var before = Problems.Count;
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
            if (Problems.Count > before)
            {
                return null;
            }

            Constructor(result);
            result.Shape = new TokenMappingShape(
                result.Members.Select(m => m.Display).ToArray(),
                result.Members.Select(m => m.AbsoluteGroup is null ? m.Name : null).ToArray(),
                result.Members.Select(m => m.Alternative).ToArray(),
                result.Members.Select(m => m.Group?.Shape).ToArray(),
                owner.ignoreCase);
            return result;
        }

        // Public instance fields and properties with a public getter that hold a value (settable, init-only or auto
        // properties), base type members first; a computed property is never listed as unmatched.
        private static IEnumerable<MemberInfo> Members(Type type)
        {
            foreach (var member in MappingRules.MembersInOrder(type, out var backed))
            {
                if (member is PropertyInfo { GetMethod.IsPublic: true } property && property.GetIndexParameters().Length == 0
                    && (property.SetMethod?.IsPublic == true || backed.Contains(property)))
                {
                    yield return member;
                }
                else if (member is FieldInfo { IsPublic: true, IsLiteral: false })
                {
                    yield return member;
                }
            }
        }

        // A required member (C# 11) is set by Create's initializer, as an init member is, and its token is required.
        private static bool IsRequired(MemberInfo member) =>
            member.GetCustomAttributesData().Any(a => a.AttributeType.FullName == "System.Runtime.CompilerServices.RequiredMemberAttribute");

        private static bool IsInitOnly(MethodInfo setter) =>
            setter.ReturnParameter.GetRequiredCustomModifiers().Any(t => t.FullName == "System.Runtime.CompilerServices.IsExternalInit");

        // The constructor a creation uses: a public parameterless one, else, for a class, the public one with the most
        // parameters that all match mapped members by name (ignoring case, as record parameters do) and type. A struct
        // never uses a parameterized one (the generator sees a parameterless constructor on every struct), so with none
        // declared it is its default value.
        private static void Constructor(ReadType type)
        {
            if (type.Type.IsAbstract)
            {
                type.CreateProblem = NotCreatable(type.Type);
                return;
            }

            var constructors = type.Type.GetConstructors();
            var chosen = constructors.FirstOrDefault(c => c.GetParameters().Length == 0)
                ?? (type.Type.IsValueType ? null : constructors
                    .Where(c => c.GetParameters().All(p => MemberFor(p, type.Members) is not null))
                    .OrderByDescending(c => c.GetParameters().Length)
                    .FirstOrDefault());
            type.Constructor = chosen;
            type.ByParameter = chosen is null ? [] : chosen.GetParameters().Select(p => MemberFor(p, type.Members)!).ToList();
            if (chosen is null && !type.Type.IsValueType)
            {
                type.CreateProblem = NotCreatable(type.Type);
            }
            else if (UnsetRequired(type) is { } unset)
            {
                type.CreateProblem = "AMB0614: The type '" + MappingRules.Display(type.Type) + "' has the required member '" + unset
                    + "', which is not mapped, so Create has no value to give it and it cannot be created; map the member, mark the constructor [SetsRequiredMembers], or populate an instance instead.";
            }
        }

        private static string NotCreatable(Type type) =>
            "AMB0610: The type '" + MappingRules.Display(type) + "' has no public parameterless constructor and no public constructor whose parameters all match mapped members, so it cannot be created; populate an instance instead.";

        // The first required member (C# 11) that is not mapped, unless the constructor carries [SetsRequiredMembers], in
        // which case the compiler asks generated code for none of them. By name, as the generator finds it.
        private static string? UnsetRequired(ReadType type)
        {
            if (type.Constructor is { } constructor
                && constructor.GetCustomAttributesData().Any(a => a.AttributeType.FullName == "System.Diagnostics.CodeAnalysis.SetsRequiredMembersAttribute"))
            {
                return null;
            }

            foreach (var member in MappingRules.MembersInOrder(type.Type, out _))
            {
                if (IsRequired(member) && type.Members.All(m => m.Symbol.Name != member.Name))
                {
                    return member.Name;
                }
            }

            return null;
        }

        private static ReadMember? MemberFor(ParameterInfo parameter, List<ReadMember> members) =>
            members.FirstOrDefault(m => string.Equals(m.Symbol.Name, parameter.Name, StringComparison.OrdinalIgnoreCase) && m.Type == parameter.ParameterType);

        private ReadMember? Member(Type mapped, MemberInfo symbol, List<Type> path, Dictionary<string, MemberInfo> names)
        {
            if (MappingRules.Attribute<TokenIgnoreAttribute>(symbol) is not null)
            {
                foreach (var (other, present) in new (string, bool)[]
                {
                    ("TokenName", MappingRules.Attribute<TokenNameAttribute>(symbol) is not null),
                    ("TokenPath", MappingRules.Attribute<TokenPathAttribute>(symbol) is not null),
                    ("TokenRequired", MappingRules.Attribute<TokenRequiredAttribute>(symbol) is not null),
                    ("TokenConverter", MappingRules.Attribute<TokenConverterAttribute>(symbol) is not null),
                    ("TokenType", MappingRules.Attribute<TokenTypeAttribute>(symbol) is not null),
                })
                {
                    if (present)
                    {
                        Conflicting(symbol, "TokenIgnore", other);
                        break;
                    }
                }

                return null;
            }

            var given = MappingRules.Attribute<TokenNameAttribute>(symbol)?.Name;
            var absolute = MappingRules.Attribute<TokenPathAttribute>(symbol)?.Path;
            if (given is not null && absolute is not null)
            {
                Conflicting(symbol, "TokenName", "TokenPath");
                return null;
            }

            var requiredMember = IsRequired(symbol);
            var setter = (symbol as PropertyInfo)?.SetMethod is { IsPublic: true } publicSetter ? publicSetter : null;
            var member = new ReadMember(symbol, MappingRules.TypeOf(symbol), MappingRules.SimpleName(mapped) + "." + symbol.Name)
            {
                Required = requiredMember || MappingRules.Attribute<TokenRequiredAttribute>(symbol) is not null,
                RequiredMember = requiredMember,
                Settable = symbol is PropertyInfo
                    ? setter is not null && !IsInitOnly(setter)
                    : !((FieldInfo)symbol).IsInitOnly,
                InitOnly = (setter is not null && IsInitOnly(setter)) || requiredMember,
            };

            if (absolute is not null)
            {
                if (absolute.Split('.').Any(name => !MappingRules.IsValidName(name)))
                {
                    InvalidName(symbol, absolute);
                    return null;
                }

                var last = absolute.LastIndexOf('.');
                member.AbsoluteGroup = last < 0 ? string.Empty : absolute.Substring(0, last);
                member.Name = last < 0 ? absolute : absolute.Substring(last + 1);
            }
            else
            {
                member.Name = given ?? symbol.Name;
                var policyName = given is null ? MappingRules.Apply(owner.policy, symbol.Name) : member.Name;
                member.Alternative = policyName == member.Name ? null : policyName;
                if (!MappingRules.IsValidName(member.Name))
                {
                    InvalidName(symbol, member.Name);
                    return null;
                }

                // Two members read one name when either name of one (given or declared, and the policy's) is a name of the other.
                foreach (var read in new[] { member.Name, member.Alternative })
                {
                    if (read is not null && names.TryGetValue(read, out var twin))
                    {
                        Problems.Add("AMB0608", "The members '" + twin.Name + "' and '" + symbol.Name + "' of '" + MappingRules.SimpleName(mapped) + "' both read '" + read + "'.");
                        return null;
                    }
                }

                names[member.Name] = symbol;
                if (member.Alternative is not null)
                {
                    names[member.Alternative] = symbol;
                }
            }

            return Shape(member, path) ? member : null;
        }

        // Decides whether the member reads a token, a group or a dictionary; false after a problem.
        private bool Shape(ReadMember member, List<Type> path)
        {
            var tokenType = MappingRules.Attribute<TokenTypeAttribute>(member.Symbol)?.Type;
            if (MappingRules.Attribute<TokenConverterAttribute>(member.Symbol) is { } converter)
            {
                member.Leaf = Converted(member, converter, tokenType);
                return member.Leaf is not null;
            }

            if (LeafOf(member.Symbol.Name, member.Type, tokenType, out var leaf))
            {
                member.Leaf = leaf;
                return leaf is not null;
            }

            if (tokenType is not null)
            {
                DoesNotFit(member.Symbol.Name, member.Type, tokenType);
                return false;
            }

            if (MappingRules.DictionaryValue(member.Type, viaInterfaces: false) is { } entry)
            {
                member.ReadOnlyDictionary = member.Type.GetGenericTypeDefinition() == typeof(IReadOnlyDictionary<,>);
                member.NewDictionary = typeof(Dictionary<,>).MakeGenericType(typeof(string), entry);
                member.Indexer = typeof(IDictionary<,>).MakeGenericType(typeof(string), entry).GetProperty("Item")!.SetMethod!;
                if (LeafOf(member.Symbol.Name, entry, null, out var entryLeaf))
                {
                    member.EntryLeaf = entryLeaf;
                    return entryLeaf is not null;
                }

                member.EntryGroup = GroupOf(member, entry, path);
                if (member.EntryGroup is { CanCreate: false })
                {
                    Unsupported(member.Symbol.Name, member.Type);
                    return false;
                }

                return member.EntryGroup is not null;
            }

            member.Group = GroupOf(member, member.Type, path);
            return member.Group is not null;
        }

        private ReadType? GroupOf(ReadMember member, Type type, List<Type> path)
        {
            if (MappingRules.IsGroupType(type))
            {
                if (path.Contains(type))
                {
                    Problems.Add("AMB0604", "The member '" + member.Symbol.Name + "' makes the type '" + MappingRules.Display(type) + "' contain itself; a token document is a tree.");
                    return null;
                }

                if (path.Count > MappingRules.MaxDepth)
                {
                    Problems.Add("AMB0605", "The member '" + member.Symbol.Name + "' nests groups deeper than a token document allows.");
                    return null;
                }

                return Map(type, path);
            }

            Unsupported(member.Symbol.Name, type);
            return null;
        }

        // True when the type reads from one token; leaf is null after a problem.
        private bool LeafOf(string memberName, Type type, string? tokenType, out Leaf? leaf)
        {
            leaf = null;
            if (Nullable.GetUnderlyingType(type) is { } underlying)
            {
                return LeafOf(memberName, underlying, tokenType, out leaf);
            }

            if (Natural(type) is { } natural)
            {
                if (tokenType is not null && tokenType != natural.Type)
                {
                    DoesNotFit(memberName, type, tokenType);
                    return true;
                }

                leaf = new Leaf(natural.Read);
                return true;
            }

            if (type == typeof(string) && tokenType == "fontFamily")
            {
                leaf = new Leaf((ref c, s, n, o, m, out v) =>
                {
                    var read = c.ReadFontName(s, n, o, m, out var name);
                    v = name;
                    return read;
                });
                return true;
            }

            if (MappingRules.IsNonStandard(type))
            {
                if (tokenType is null)
                {
                    Problems.Add("AMB0602", "The member '" + memberName + "' has the type '" + MappingRules.Display(type) + "', which no official DTCG type holds; map it with [TokenType], [TokenConverter] or leave it out with [TokenIgnore].");
                }
                else
                {
                    DoesNotFit(memberName, type, tokenType);
                }

                return true;
            }

            return false;
        }

        // The DTCG type and read of a type the rules read from one token directly ("raw" for a RawTokenValue).
        private static (string Type, LeafRead Read)? Natural(Type type)
        {
            if (type == typeof(double))
            {
                return ("number", Number);
            }

            if (type == typeof(float))
            {
                return ("number", (ref c, s, n, o, m, out v) =>
                {
                    var read = c.ReadSingle(s, n, o, m, out var number);
                    v = read ? number : null;
                    return read;
                });
            }

            if (type == typeof(decimal))
            {
                return ("number", (ref c, s, n, o, m, out v) =>
                {
                    v = null;
                    if (!c.ReadNumber(s, n, o, m, out var number) || !c.Within(s, n, o, m, number, DecimalLimit, "decimal"))
                    {
                        return false;
                    }

                    v = (decimal)number;
                    return true;
                });
            }

            // Read from the token's digits, as generated code reads them: a double holds integers exactly only up to 2^53.
            if (type == typeof(long))
            {
                return ("number", (ref c, s, n, o, m, out v) =>
                {
                    var read = c.ReadInt64(s, n, o, m, out var number);
                    v = read ? number : null;
                    return read;
                });
            }

            if (type == typeof(ulong))
            {
                return ("number", (ref c, s, n, o, m, out v) =>
                {
                    var read = c.ReadUInt64(s, n, o, m, out var number);
                    v = read ? number : null;
                    return read;
                });
            }

            if (MappingRules.IsNumber(type))
            {
                return ("number", Whole(type, MappingRules.Display(type), null));
            }

            if (type.IsEnum)
            {
                return ("number", Whole(Enum.GetUnderlyingType(type), MappingRules.Display(type), type));
            }

            if (type == typeof(TimeSpan))
            {
                return ("duration", (ref c, s, n, o, m, out v) =>
                {
                    var read = c.ReadTimeSpan(s, n, o, m, out var span);
                    v = span;
                    return read;
                });
            }

            if (type == typeof(RawTokenValue))
            {
                return ("raw", (ref c, s, n, o, m, out v) =>
                {
                    var read = c.ReadRaw(s, n, o, m, out var raw);
                    v = raw;
                    return read;
                });
            }

            return MappingRules.ValueTypeOf(type) is { } dtcgType ? (dtcgType, Typed(type)) : null;
        }

        private static bool Number(ref TokenMappingCollector c, TokenScope scope, string name, int ordinal, string member, out object? value)
        {
            var read = c.ReadNumber(scope, name, ordinal, member, out var number);
            value = number;
            return read;
        }

        // An integer, or an enum (enumType) through its underlying integer and only as one of its defined values.
        private static LeafRead Whole(Type integer, string display, Type? enumType)
        {
            var (min, maxExclusive) = MappingRules.Range(integer);
            var defined = enumType is null ? null : Defined(enumType);
            return (ref c, s, n, o, m, out v) =>
            {
                v = null;
                if (!c.ReadNumber(s, n, o, m, out var number) || !c.Whole(s, n, o, m, number, min, maxExclusive, display))
                {
                    return false;
                }

                if (defined is not null && !defined.Contains(number))
                {
                    c.Failed(s, n, o, m, "The value is not one of the values of '" + display + "'.");
                    return false;
                }

                v = enumType is null ? MappingRules.FromWhole(number, integer) : Enum.ToObject(enumType, MappingRules.FromWhole(number, integer));
                return true;
            };
        }

        // An enum's defined values as the generated switch compares them: as doubles, by ==, so -0 matches 0.
        private static List<double> Defined(Type enumType)
        {
            var values = new List<double>();
            foreach (var field in enumType.GetFields(BindingFlags.Public | BindingFlags.Static))
            {
                if (field.IsLiteral && field.GetRawConstantValue() is { } constant)
                {
                    values.Add(MappingRules.ToDouble(constant));
                }
            }

            return values;
        }

        // One of the core's value types, through TokenMappingCollector.Read<T>.
        private static LeafRead Typed(Type type)
        {
            if (type == typeof(TokenDimension))
            {
                return (ref c, s, n, o, m, out v) => Box(c.Read(s, n, o, m, out TokenDimension x), x, out v);
            }

            if (type == typeof(TokenDuration))
            {
                return (ref c, s, n, o, m, out v) => Box(c.Read(s, n, o, m, out TokenDuration x), x, out v);
            }

            if (type == typeof(TokenColor))
            {
                return (ref c, s, n, o, m, out v) => Box(c.Read(s, n, o, m, out TokenColor x), x, out v);
            }

            if (type == typeof(TokenFontWeight))
            {
                return (ref c, s, n, o, m, out v) => Box(c.Read(s, n, o, m, out TokenFontWeight x), x, out v);
            }

            if (type == typeof(TokenFontFamily))
            {
                return (ref c, s, n, o, m, out v) => Box(c.Read(s, n, o, m, out TokenFontFamily x), x, out v);
            }

            if (type == typeof(TokenCubicBezier))
            {
                return (ref c, s, n, o, m, out v) => Box(c.Read(s, n, o, m, out TokenCubicBezier x), x, out v);
            }

            if (type == typeof(TokenStrokeStyle))
            {
                return (ref c, s, n, o, m, out v) => Box(c.Read(s, n, o, m, out TokenStrokeStyle x), x, out v);
            }

            if (type == typeof(TokenBorder))
            {
                return (ref c, s, n, o, m, out v) => Box(c.Read(s, n, o, m, out TokenBorder x), x, out v);
            }

            if (type == typeof(TokenTransition))
            {
                return (ref c, s, n, o, m, out v) => Box(c.Read(s, n, o, m, out TokenTransition x), x, out v);
            }

            if (type == typeof(TokenShadow))
            {
                return (ref c, s, n, o, m, out v) => Box(c.Read(s, n, o, m, out TokenShadow x), x, out v);
            }

            if (type == typeof(TokenGradient))
            {
                return (ref c, s, n, o, m, out v) => Box(c.Read(s, n, o, m, out TokenGradient x), x, out v);
            }

            return (ref c, s, n, o, m, out v) => Box(c.Read(s, n, o, m, out TokenTypography x), x, out v);
        }

        private static bool Box<T>(bool read, T value, out object? boxed)
            where T : struct
        {
            boxed = value;
            return read;
        }

        private Leaf? Converted(ReadMember member, TokenConverterAttribute attribute, string? tokenType)
        {
            if (MappingRules.ConverterInterface(attribute.ConverterType, member.Type) is not { } face)
            {
                Problems.Add("AMB0603", "The converter '" + (attribute.ConverterType is null ? "?" : MappingRules.Display(attribute.ConverterType)) + "' for member '" + member.Symbol.Name + "' must implement ITokenConverter<" + MappingRules.Display(member.Type) + ", TValue> with TValue double or a DTCG value type, and have a public parameterless constructor.");
                return null;
            }

            var value = face.GetGenericArguments()[1];

            // The converter's TValue gives the token's type; a [TokenType] beside it must name the same one.
            if (tokenType is not null && tokenType != (value == typeof(double) ? "number" : MappingRules.ValueTypeOf(value)))
            {
                DoesNotFit(member.Symbol.Name, member.Type, tokenType);
                return null;
            }

            return new Leaf(
                value == typeof(double) ? Number : Typed(value),
                owner.converters.Get(attribute.ConverterType!),
                face.GetMethod(nameof(ITokenConverter<object, double>.FromToken))!);
        }

        private void Conflicting(MemberInfo symbol, string first, string second) =>
            Problems.Add("AMB0607", "The member '" + symbol.Name + "' has [" + first + "] and [" + second + "], which cannot be used together.");

        private void InvalidName(MemberInfo symbol, string name) =>
            Problems.Add("AMB0606", "The member '" + symbol.Name + "' reads '" + name + "', which DTCG does not allow: each name is not empty, does not start with '$' and holds no '{', '}' or '.' (spec 5.1.1).");

        private void DoesNotFit(string memberName, Type type, string tokenType) =>
            Problems.Add("AMB0609", "The member '" + memberName + "' of type '" + MappingRules.Display(type) + "' cannot be read from a '" + tokenType + "' token.");

        private void Unsupported(string memberName, Type type) =>
            Problems.Add("AMB0601", "The member '" + memberName + "' has the type '" + MappingRules.Display(type) + "', which has no DTCG mapping to read; add [TokenConverter] or [TokenIgnore].");
    }
}
