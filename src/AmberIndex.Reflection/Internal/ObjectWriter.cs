using System;
using System.Collections;
using System.Collections.Generic;
using System.Diagnostics.CodeAnalysis;
using System.Globalization;
using System.Reflection;
using AmberIndex.Mapping;

namespace AmberIndex.Reflection.Internal;

/// <summary>
/// Object to token by reflection: the writer the Phase 05 generator emits for a type (ObjectTokensAnalyzer), built once
/// per type from its runtime members and run through the core's <see cref="TokenDocumentBuilder"/>, so both routes write
/// the same bytes. A type the generator would reject throws its diagnostics instead.
/// </summary>
[RequiresUnreferencedCode(TokenReflectionContext.Unreferenced)]
[RequiresDynamicCode(TokenReflectionContext.Dynamic)]
internal sealed class ObjectWriter
{
    private readonly TokenNamingPolicy policy;
    private readonly ConverterCache converters;
    private readonly object gate = new();
    private readonly Dictionary<Type, TypeWriter> writers = [];
    private readonly Dictionary<Type, string> failures = [];

    public ObjectWriter(TokenNamingPolicy policy, ConverterCache converters)
    {
        this.policy = policy;
        this.converters = converters;
    }

    internal delegate void ValueWrite(TokenDocumentBuilder builder, string path, object? value);

    /// <summary>The writer for a root type, analyzed on first use.</summary>
    public TypeWriter For(Type root)
    {
        lock (gate)
        {
            if (writers.TryGetValue(root, out var known))
            {
                return known;
            }

            if (failures.TryGetValue(root, out var message))
            {
                throw new InvalidOperationException(message);
            }

            var analysis = new Analysis(this);
            var writer = analysis.Writer(root, []);
            if (analysis.Problems.Count > 0)
            {
                var error = analysis.Problems.ToException(root);
                failures[root] = error.Message;
                throw error;
            }

            foreach (var pair in analysis.Added)
            {
                writers[pair.Key] = pair.Value;
            }

            return writer;
        }
    }

    // A value of double or one of the DTCG value types, written with the builder's matching overload.
    private static void WriteValue(TokenDocumentBuilder builder, string path, object value)
    {
        switch (value)
        {
            case double number: builder.Token(path, number); break;
            case TokenDimension dimension: builder.Token(path, dimension); break;
            case TokenDuration duration: builder.Token(path, duration); break;
            case TokenColor color: builder.Token(path, color); break;
            case TokenFontWeight weight: builder.Token(path, weight); break;
            case TokenFontFamily family: builder.Token(path, family); break;
            case TokenCubicBezier curve: builder.Token(path, curve); break;
            case TokenStrokeStyle stroke: builder.Token(path, stroke); break;
            case TokenBorder border: builder.Token(path, border); break;
            case TokenTransition transition: builder.Token(path, transition); break;
            case TokenShadow shadow: builder.Token(path, shadow); break;
            case TokenGradient gradient: builder.Token(path, gradient); break;
            default: builder.Token(path, (TokenTypography)value); break;
        }
    }

    /// <summary>One group type's members, written in order.</summary>
    [RequiresUnreferencedCode(TokenReflectionContext.Unreferenced)]
    [RequiresDynamicCode(TokenReflectionContext.Dynamic)]
    internal sealed class TypeWriter
    {
        public List<MemberWrite> Members { get; } = [];

        public void Write(TokenDocumentBuilder builder, string prefix, object value)
        {
            foreach (var member in Members)
            {
                var path = prefix + member.Name;
                member.Write(builder, path, MappingRules.Get(member.Member, value));
                if (member.Description is { } description && builder.Contains(path))
                {
                    builder.Describe(path, description);
                }

                if (member.Deprecated is { } deprecated && builder.Contains(path))
                {
                    builder.Deprecate(path, deprecated.Reason);
                }
            }
        }
    }

    /// <summary>One member: its token or group name, how its value is written, and its metadata.</summary>
    internal sealed class MemberWrite
    {
        public MemberWrite(MemberInfo member, string name, ValueWrite write, string? description, TokenDeprecatedAttribute? deprecated)
        {
            Member = member;
            Name = name;
            Write = write;
            Description = description;
            Deprecated = deprecated;
        }

        public MemberInfo Member { get; }

        public string Name { get; }

        public string? Description { get; }

        public TokenDeprecatedAttribute? Deprecated { get; }

        public ValueWrite Write { get; }
    }

    /// <summary>The mapping of one root type, as the generator's Analysis: a writer per group type, and the problems found.</summary>
    [RequiresUnreferencedCode(TokenReflectionContext.Unreferenced)]
    [RequiresDynamicCode(TokenReflectionContext.Dynamic)]
    private sealed class Analysis
    {
        private readonly ObjectWriter owner;

        public Analysis(ObjectWriter owner)
        {
            this.owner = owner;
        }

        public MappingProblems Problems { get; } = new();

        public Dictionary<Type, TypeWriter> Added { get; } = [];

        public TypeWriter Writer(Type type, List<Type> path)
        {
            if (owner.writers.TryGetValue(type, out var known) || Added.TryGetValue(type, out known))
            {
                return known;
            }

            var writer = new TypeWriter();
            Added[type] = writer;
            path.Add(type);
            var names = new Dictionary<string, MemberInfo>(StringComparer.Ordinal);
            foreach (var member in MappingRules.MembersInOrder(type, out _))
            {
                if (member is PropertyInfo { GetMethod.IsPublic: true } property && property.GetIndexParameters().Length == 0
                    || member is FieldInfo { IsPublic: true })
                {
                    Member(type, member, path, names, writer.Members);
                }
            }

            path.RemoveAt(path.Count - 1);
            return writer;
        }

        private void Member(Type owner, MemberInfo member, List<Type> path, Dictionary<string, MemberInfo> names, List<MemberWrite> members)
        {
            if (MappingRules.Attribute<TokenIgnoreAttribute>(member) is not null)
            {
                return;
            }

            var tokenName = MappingRules.Attribute<TokenNameAttribute>(member)?.Name ?? MappingRules.Apply(this.owner.policy, member.Name);
            if (!MappingRules.IsValidName(tokenName))
            {
                Problems.Add("AMB0506", "The member '" + member.Name + "' would be named '" + tokenName + "', which DTCG does not allow: a name is not empty, does not start with '$' and holds no '{', '}' or '.' (spec 5.1.1).");
                return;
            }

            if (names.TryGetValue(tokenName, out var other))
            {
                Problems.Add("AMB0507", "The members '" + other.Name + "' and '" + member.Name + "' of '" + MappingRules.SimpleName(owner) + "' are both named '" + tokenName + "'.");
                return;
            }

            names[tokenName] = member;
            if (Value(member, MappingRules.TypeOf(member), attributes: true, path, path.Count) is not { } write)
            {
                return;
            }

            members.Add(new MemberWrite(
                member,
                tokenName,
                write,
                MappingRules.Attribute<TokenDescriptionAttribute>(member)?.Description,
                MappingRules.Attribute<TokenDeprecatedAttribute>(member)));
        }

        // How one value is written at a path; null after a problem. Dictionary entries take no member attributes.
        private ValueWrite? Value(MemberInfo member, Type type, bool attributes, List<Type> path, int depth)
        {
            if (depth > MappingRules.MaxDepth)
            {
                Problems.Add("AMB0505", "The member '" + member.Name + "' nests groups deeper than a token document allows.");
                return null;
            }

            var tokenType = attributes ? MappingRules.Attribute<TokenTypeAttribute>(member)?.Type : null;
            if ((attributes ? MappingRules.Attribute<TokenConverterAttribute>(member) : null) is { } converter)
            {
                return Converted(member, type, converter, tokenType);
            }

            if (Nullable.GetUnderlyingType(type) is { } underlying)
            {
                var inner = Value(member, underlying, attributes, path, depth);
                return inner is null ? null : (builder, at, value) =>
                {
                    if (value is not null)
                    {
                        inner(builder, at, value);
                    }
                };
            }

            if (Natural(type) is { } natural)
            {
                if (tokenType is not null && tokenType != natural.Type)
                {
                    return DoesNotFit(member, type, tokenType);
                }

                return natural.Write;
            }

            if (type == typeof(string) && tokenType == "fontFamily")
            {
                return (builder, at, value) =>
                {
                    if (value is string name)
                    {
                        builder.Token(at, new TokenFontFamily(name));
                    }
                };
            }

            if (MappingRules.IsNonStandard(type))
            {
                if (tokenType is null)
                {
                    Problems.Add("AMB0502", "The member '" + member.Name + "' has the type '" + MappingRules.Display(type) + "', which no official DTCG type holds; map it with [TokenType], [TokenConverter] or leave it out with [TokenIgnore].");
                    return null;
                }

                return DoesNotFit(member, type, tokenType);
            }

            if (tokenType is not null)
            {
                return DoesNotFit(member, type, tokenType);
            }

            if (MappingRules.DictionaryValue(type, viaInterfaces: true) is { } valueType)
            {
                return Dictionary(member, valueType, path, depth);
            }

            if (MappingRules.IsGroupType(type))
            {
                if (path.Contains(type))
                {
                    Problems.Add("AMB0504", "The member '" + member.Name + "' makes the type '" + MappingRules.Display(type) + "' contain itself; a token document is a tree.");
                    return null;
                }

                var writer = Writer(type, path);
                if (type.IsValueType)
                {
                    return (builder, at, value) =>
                    {
                        builder.Group(at);
                        writer.Write(builder, at + ".", value!);
                    };
                }

                return (builder, at, value) =>
                {
                    if (value is not null)
                    {
                        builder.Group(at);
                        writer.Write(builder, at + ".", value);
                    }
                };
            }

            Problems.Add("AMB0501", "The member '" + member.Name + "' has the type '" + MappingRules.Display(type) + "', which has no DTCG mapping; add [TokenConverter] or [TokenIgnore].");
            return null;
        }

        private ValueWrite? DoesNotFit(MemberInfo member, Type type, string tokenType)
        {
            Problems.Add("AMB0508", "The member '" + member.Name + "' of type '" + MappingRules.Display(type) + "' cannot be written as a '" + tokenType + "' token.");
            return null;
        }

        // A string-keyed dictionary: a group, and each entry a token or group named by its key, in the dictionary's order.
        private ValueWrite? Dictionary(MemberInfo member, Type valueType, List<Type> path, int depth)
        {
            if (Value(member, valueType, attributes: false, path, depth + 1) is not { } inner)
            {
                return null;
            }

            var entryType = typeof(KeyValuePair<,>).MakeGenericType(typeof(string), valueType);
            var enumerate = typeof(IEnumerable<>).MakeGenericType(entryType).GetMethod(nameof(IEnumerable.GetEnumerator))!;
            var key = entryType.GetProperty(nameof(KeyValuePair<string, object>.Key))!;
            var entryValue = entryType.GetProperty(nameof(KeyValuePair<string, object>.Value))!;
            return (builder, at, value) =>
            {
                if (value is null)
                {
                    return;
                }

                builder.Group(at);
                var entries = (IEnumerator)MappingRules.Invoke(enumerate, value, [])!;
                try
                {
                    while (entries.MoveNext())
                    {
                        var entry = entries.Current!;
                        inner(builder, at + "." + (string)key.GetValue(entry)!, entryValue.GetValue(entry));
                    }
                }
                finally
                {
                    (entries as IDisposable)?.Dispose();
                }
            };
        }

        private ValueWrite? Converted(MemberInfo member, Type type, TokenConverterAttribute attribute, string? tokenType)
        {
            if (MappingRules.ConverterInterface(attribute.ConverterType, type) is not { } face)
            {
                Problems.Add("AMB0503", "The converter '" + (attribute.ConverterType is null ? "?" : MappingRules.Display(attribute.ConverterType)) + "' for member '" + member.Name + "' must implement ITokenConverter<" + MappingRules.Display(type) + ", TValue> with TValue double or a DTCG value type, and have a public parameterless constructor.");
                return null;
            }

            // The converter's TValue gives the token's type; a [TokenType] beside it must name the same one.
            var value = face.GetGenericArguments()[1];
            if (tokenType is not null && tokenType != (value == typeof(double) ? "number" : MappingRules.ValueTypeOf(value)))
            {
                Problems.Add("AMB0508", "The member '" + member.Name + "' of type '" + MappingRules.Display(type) + "' cannot be written as a '" + tokenType + "' token.");
                return null;
            }

            var converter = owner.converters.Get(attribute.ConverterType!);
            var toToken = face.GetMethod(nameof(ITokenConverter<object, double>.ToToken))!;
            return (builder, at, value) => WriteValue(builder, at, MappingRules.Invoke(toToken, converter, [value])!);
        }

        // The DTCG type and writer of a type the rules write as one token directly.
        private static (string Type, ValueWrite Write)? Natural(Type type)
        {
            // As the generated writer calls the builder: a float through its float overload (its own shortest text), an
            // integer through its long or ulong overload (every digit), anything else as a double.
            if (type == typeof(ulong))
            {
                return ("number", (builder, at, value) => builder.Token(at, (ulong)value!));
            }

            if (type == typeof(float))
            {
                return ("number", (builder, at, value) => builder.Token(at, (float)value!));
            }

            if (!type.IsEnum && Type.GetTypeCode(type) is TypeCode.Byte or TypeCode.SByte or TypeCode.Int16 or TypeCode.UInt16
                or TypeCode.Int32 or TypeCode.UInt32 or TypeCode.Int64)
            {
                return ("number", (builder, at, value) => builder.Token(at, Convert.ToInt64(value, CultureInfo.InvariantCulture)));
            }

            if (MappingRules.IsNumber(type) || type.IsEnum)
            {
                return ("number", (builder, at, value) => builder.Token(at, MappingRules.ToDouble(value!)));
            }

            if (type == typeof(TimeSpan))
            {
                return ("duration", (builder, at, value) => builder.Token(at, new TokenDuration(((TimeSpan)value!).TotalMilliseconds, TokenDurationUnit.Milliseconds)));
            }

            if (MappingRules.ValueTypeOf(type) is { } dtcgType)
            {
                return (dtcgType, (builder, at, value) => WriteValue(builder, at, value!));
            }

            return null;
        }
    }
}

/// <summary>One instance of each converter type per context, created as generated code creates its converter fields.</summary>
[RequiresUnreferencedCode(TokenReflectionContext.Unreferenced)]
[RequiresDynamicCode(TokenReflectionContext.Dynamic)]
internal sealed class ConverterCache
{
    private readonly Dictionary<Type, object> converters = [];

    public object Get(Type converterType)
    {
        lock (converters)
        {
            if (!converters.TryGetValue(converterType, out var converter))
            {
                converter = MappingRules.New(converterType, converterType.GetConstructor(Type.EmptyTypes));
                converters[converterType] = converter;
            }

            return converter;
        }
    }
}
