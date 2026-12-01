using System;
using System.Collections;
using System.Collections.Generic;
using System.Diagnostics.CodeAnalysis;
using System.Globalization;
using System.Linq;
using System.Reflection;
using System.Text;
using AmberIndex.Mapping;

namespace AmberIndex.Reflection.Internal;

/// <summary>
/// The shared mapping rules (plan/done/phase-05-appendix/mapping-rules.md) as both generators apply them to symbols, applied
/// here to runtime types. Keep in step with src/AmberIndex.Generators: MappingNames, and the Members, NaturalType,
/// IsGroupType and DictionaryValue of ObjectTokensAnalyzer and TokenMappingAnalyzer.
/// </summary>
[RequiresUnreferencedCode(TokenReflectionContext.Unreferenced)]
[RequiresDynamicCode(TokenReflectionContext.Dynamic)]
internal static class MappingRules
{
    // The generators bound what a type graph without cycles can nest, under the document's 64 levels.
    public const int MaxDepth = 60;

    private const BindingFlags Declared = BindingFlags.Public | BindingFlags.NonPublic | BindingFlags.Instance | BindingFlags.DeclaredOnly;

    private static readonly Dictionary<Type, string> ValueTypes = new()
    {
        [typeof(TokenDimension)] = "dimension",
        [typeof(TokenDuration)] = "duration",
        [typeof(TokenColor)] = "color",
        [typeof(TokenFontWeight)] = "fontWeight",
        [typeof(TokenFontFamily)] = "fontFamily",
        [typeof(TokenCubicBezier)] = "cubicBezier",
        [typeof(TokenStrokeStyle)] = "strokeStyle",
        [typeof(TokenBorder)] = "border",
        [typeof(TokenTransition)] = "transition",
        [typeof(TokenShadow)] = "shadow",
        [typeof(TokenGradient)] = "gradient",
        [typeof(TokenTypography)] = "typography",
    };

    private static readonly Dictionary<Type, string> Keywords = new()
    {
        [typeof(bool)] = "bool", [typeof(byte)] = "byte", [typeof(sbyte)] = "sbyte", [typeof(short)] = "short",
        [typeof(ushort)] = "ushort", [typeof(int)] = "int", [typeof(uint)] = "uint", [typeof(long)] = "long",
        [typeof(ulong)] = "ulong", [typeof(float)] = "float", [typeof(double)] = "double", [typeof(decimal)] = "decimal",
        [typeof(char)] = "char", [typeof(string)] = "string", [typeof(object)] = "object",
    };

    /// <summary>The DTCG type of one of the core's value types, or null.</summary>
    public static string? ValueTypeOf(Type type) => ValueTypes.TryGetValue(type, out var name) ? name : null;

    /// <summary>Whether the type is one the rules write and read as a <c>number</c> (not an enum).</summary>
    public static bool IsNumber(Type type) => Type.GetTypeCode(type) is TypeCode.Double or TypeCode.Single or TypeCode.Decimal
        or TypeCode.Byte or TypeCode.SByte or TypeCode.Int16 or TypeCode.UInt16 or TypeCode.Int32 or TypeCode.UInt32
        or TypeCode.Int64 or TypeCode.UInt64 && !type.IsEnum;

    /// <summary>Whether the type has no official DTCG type: <c>bool</c>, <c>string</c> or <c>char</c>.</summary>
    public static bool IsNonStandard(Type type) => type == typeof(bool) || type == typeof(string) || type == typeof(char);

    /// <summary>Applies a naming policy to a member name, as the generators' MappingNames does.</summary>
    public static string Apply(TokenNamingPolicy policy, string name) => policy switch
    {
        TokenNamingPolicy.CamelCase => name.Length == 0 ? name : char.ToLowerInvariant(name[0]) + name.Substring(1),
        TokenNamingPolicy.KebabCase => Words(name, '-'),
        TokenNamingPolicy.SnakeCase => Words(name, '_'),
        _ => name,
    };

    /// <summary>Whether DTCG allows the name (spec 5.1.1): not empty, no leading <c>$</c>, no <c>{</c>, <c>}</c> or <c>.</c>.</summary>
    public static bool IsValidName(string name) => name.Length > 0 && name[0] != '$' && name.IndexOfAny(['{', '}', '.']) < 0;

    /// <summary>
    /// The type's public and non-public instance fields and properties in declaration order, base type members first.
    /// Metadata keeps fields in declaration order (an auto property's backing field where the property is) and
    /// properties in declaration order, but not where one sits against the other; a property with no backing field goes
    /// just before the next property that has one, or after the last field.
    /// </summary>
    public static List<MemberInfo> MembersInOrder(Type type, out HashSet<PropertyInfo> backed)
    {
        backed = [];
        var chain = new List<Type>();
        for (var current = type; current is not null && current != typeof(object) && current != typeof(ValueType); current = current.BaseType)
        {
            chain.Insert(0, current);
        }

        var members = new List<MemberInfo>();
        foreach (var declaring in chain)
        {
            var fields = declaring.GetFields(Declared).OrderBy(f => f.MetadataToken).ToList();
            var properties = declaring.GetProperties(Declared).OrderBy(p => p.MetadataToken).ToList();
            var next = 0;
            foreach (var field in fields)
            {
                var anchored = BackedProperty(field, properties);
                if (anchored < 0)
                {
                    members.Add(field);
                    continue;
                }

                backed.Add(properties[anchored]);
                for (; next <= anchored; next++)
                {
                    members.Add(properties[next]);
                }
            }

            for (; next < properties.Count; next++)
            {
                members.Add(properties[next]);
            }
        }

        return WithOverrides(members);
    }

    // A property and its overrides are one member, as the generators' MappingMembers lists them: in the place of the
    // declaration that started the chain, as the most derived override that declares every accessor the property has, else
    // as that declaration, whose accessors an override of one accessor alone leaves in place. An override is found by its
    // accessors' base definitions (each accessor, since an override may declare one alone), or, for a covariant override
    // (which the compiler emits as a new slot marked PreserveBaseOverrides), by name.
    private static List<MemberInfo> WithOverrides(List<MemberInfo> members)
    {
        var declared = new Dictionary<(Module, int), int>();
        var byName = new Dictionary<string, int>(StringComparer.Ordinal);
        var result = new List<MemberInfo>(members.Count);
        foreach (var member in members)
        {
            if (member is not PropertyInfo property)
            {
                result.Add(member);
                continue;
            }

            var at = -1;
            foreach (var accessor in Accessors(property))
            {
                var root = accessor.GetBaseDefinition();
                if (root.DeclaringType != accessor.DeclaringType && declared.TryGetValue((root.Module, root.MetadataToken), out at))
                {
                    break;
                }

                at = -1;
            }

            if (at < 0 && Accessors(property).Any(PreservesBaseOverrides) && byName.TryGetValue(property.Name, out var named))
            {
                at = named;
            }

            if (at < 0)
            {
                at = result.Count;
                result.Add(property);
            }
            else if (result[at] is PropertyInfo current
                && (current.GetMethod is null || property.GetMethod is not null) && (current.SetMethod is null || property.SetMethod is not null))
            {
                result[at] = property;
            }

            foreach (var accessor in Accessors(property))
            {
                var root = accessor.GetBaseDefinition();
                declared[(root.Module, root.MetadataToken)] = at;
                declared[(accessor.Module, accessor.MetadataToken)] = at;
            }

            if (Accessors(property).Any(a => a.IsVirtual))
            {
                byName[property.Name] = at;
            }
        }

        return result;

        static IEnumerable<MethodInfo> Accessors(PropertyInfo property)
        {
            if (property.GetMethod is { } getter)
            {
                yield return getter;
            }

            if (property.SetMethod is { } setter)
            {
                yield return setter;
            }
        }

        static bool PreservesBaseOverrides(MethodInfo accessor) =>
            accessor.GetCustomAttributesData().Any(a => a.AttributeType.FullName == "System.Runtime.CompilerServices.PreserveBaseOverridesAttribute");
    }

    /// <summary>The attribute of type <typeparamref name="T"/> declared on the member, or null.</summary>
    public static T? Attribute<T>(MemberInfo member)
        where T : Attribute => (T?)System.Attribute.GetCustomAttribute(member, typeof(T), inherit: false);

    /// <summary>A member's type: a property's or a field's.</summary>
    public static Type TypeOf(MemberInfo member) => member is PropertyInfo property ? property.PropertyType : ((FieldInfo)member).FieldType;

    /// <summary>A class or struct the rules map as a group: not a collection, delegate, framework or AmberIndex type.</summary>
    public static bool IsGroupType(Type type)
    {
        if (type.IsInterface || type.IsArray || type.IsPointer || type.IsByRef || type.IsEnum || type.IsPrimitive || type.IsGenericParameter
            || typeof(Delegate).IsAssignableFrom(type) || (!type.IsClass && !type.IsValueType))
        {
            return false;
        }

        return !typeof(IEnumerable).IsAssignableFrom(type) && type.Namespace is not ("System" or "AmberIndex");
    }

    /// <summary>
    /// The value type of a string-keyed dictionary, or null: the type itself or, when <paramref name="viaInterfaces"/>
    /// (the write side), any interface it implements, being <c>Dictionary</c>, <c>IDictionary</c> or <c>IReadOnlyDictionary</c>.
    /// </summary>
    public static Type? DictionaryValue(Type type, bool viaInterfaces)
    {
        IEnumerable<Type> candidates = viaInterfaces ? new[] { type }.Concat(type.GetInterfaces()) : [type];
        foreach (var candidate in candidates)
        {
            if (candidate.IsGenericType && candidate.GetGenericArguments() is { Length: 2 } arguments && arguments[0] == typeof(string))
            {
                var definition = candidate.GetGenericTypeDefinition();
                if (definition == typeof(Dictionary<,>) || definition == typeof(IDictionary<,>) || definition == typeof(IReadOnlyDictionary<,>))
                {
                    return arguments[1];
                }
            }
        }

        return null;
    }

    /// <summary>
    /// The converter's <c>ITokenConverter&lt;model, TValue&gt;</c> when the converter is usable: concrete, with a public
    /// parameterless constructor, and <c>TValue</c> <see cref="double"/> or a DTCG value type; else null.
    /// </summary>
    public static Type? ConverterInterface(Type? converter, Type model)
    {
        if (converter is null || converter.IsAbstract || converter.IsGenericTypeDefinition
            || (!converter.IsValueType && converter.GetConstructor(Type.EmptyTypes) is null))
        {
            return null;
        }

        var face = converter.GetInterfaces().FirstOrDefault(i =>
            i.IsGenericType && i.GetGenericTypeDefinition() == typeof(ITokenConverter<,>) && i.GetGenericArguments()[0] == model);
        return face is not null && (face.GetGenericArguments()[1] == typeof(double) || ValueTypeOf(face.GetGenericArguments()[1]) is not null) ? face : null;
    }

    /// <summary>The C# name of a type as the generators' messages show it: <c>int</c>, <c>Game.Mood</c>, <c>System.Collections.Generic.List&lt;double&gt;</c>.</summary>
    public static string Display(Type type)
    {
        if (Keywords.TryGetValue(type, out var keyword))
        {
            return keyword;
        }

        if (Nullable.GetUnderlyingType(type) is { } inner)
        {
            return Display(inner) + "?";
        }

        if (type.IsArray)
        {
            return Display(type.GetElementType()!) + "[" + new string(',', type.GetArrayRank() - 1) + "]";
        }

        var text = new StringBuilder();
        var arguments = type.IsGenericType ? type.GetGenericArguments() : Type.EmptyTypes;
        var used = 0;
        var outer = new List<Type>();
        for (var current = type; current is not null; current = current.IsNested ? current.DeclaringType : null)
        {
            outer.Insert(0, current);
        }

        if (!string.IsNullOrEmpty(type.Namespace))
        {
            text.Append(type.Namespace).Append('.');
        }

        for (var i = 0; i < outer.Count; i++)
        {
            var name = outer[i].Name;
            var tick = name.IndexOf("`", StringComparison.Ordinal);
            text.Append(tick < 0 ? name : name.Substring(0, tick));
            var count = tick < 0 ? 0 : int.Parse(name.Substring(tick + 1), CultureInfo.InvariantCulture);
            if (count > 0)
            {
                text.Append('<').Append(string.Join(", ", arguments.Skip(used).Take(count).Select(Display))).Append('>');
                used += count;
            }

            if (i < outer.Count - 1)
            {
                text.Append('.');
            }
        }

        return text.ToString();
    }

    /// <summary>A type's simple name as Roslyn gives it: no generic arity, no namespace or outer type.</summary>
    public static string SimpleName(Type type)
    {
        var tick = type.Name.IndexOf("`", StringComparison.Ordinal);
        return tick < 0 ? type.Name : type.Name.Substring(0, tick);
    }

    /// <summary>The value of a number or enum member as a <see cref="double"/>, as the generated <c>(double)</c> casts convert it.</summary>
    public static double ToDouble(object value) => value switch
    {
        double d => d,
        float f => f,
        decimal m => (double)m,
        byte b => b,
        sbyte b => b,
        short s => s,
        ushort s => s,
        int i => i,
        uint i => i,
        long l => l,
        ulong l => l,
        Enum e => ToDouble(Convert.ChangeType(e, Enum.GetUnderlyingType(e.GetType()), CultureInfo.InvariantCulture)),
        _ => throw new InvalidOperationException("Not a number: " + value.GetType()),
    };

    /// <summary>A whole number that fits <paramref name="type"/> (an integer or an enum's underlying type), boxed as that type.</summary>
    public static object FromWhole(double value, Type type) => Type.GetTypeCode(type) switch
    {
        TypeCode.SByte => (sbyte)value,
        TypeCode.Byte => (byte)value,
        TypeCode.Int16 => (short)value,
        TypeCode.UInt16 => (ushort)value,
        TypeCode.Int32 => (int)value,
        TypeCode.UInt32 => (uint)value,
        TypeCode.Int64 => (long)value,
        _ => (ulong)value,
    };

    /// <summary>The range an integer type holds, as the generated <c>c.Whole</c> checks it: <c>[Min, MaxExclusive)</c>.</summary>
    public static (double Min, double MaxExclusive) Range(Type type) => Type.GetTypeCode(type) switch
    {
        TypeCode.SByte => (-128d, 128d),
        TypeCode.Byte => (0d, 256d),
        TypeCode.Int16 => (-32768d, 32768d),
        TypeCode.UInt16 => (0d, 65536d),
        TypeCode.Int32 => (-2147483648d, 2147483648d),
        TypeCode.UInt32 => (0d, 4294967296d),
        TypeCode.Int64 => (-9223372036854775808d, 9223372036854775808d),
        _ => (0d, 18446744073709551616d),
    };

    /// <summary>Calls a member through reflection, rethrowing what it throws as itself, as a direct call would.</summary>
    public static object? Invoke(MethodBase method, object? target, object?[] arguments)
    {
        try
        {
            return method is ConstructorInfo constructor ? constructor.Invoke(arguments) : method.Invoke(target, arguments);
        }
        catch (TargetInvocationException exception) when (exception.InnerException is not null)
        {
            System.Runtime.ExceptionServices.ExceptionDispatchInfo.Capture(exception.InnerException).Throw();
            throw;
        }
    }

    /// <summary>Reads a field or property, rethrowing what a getter throws.</summary>
    public static object? Get(MemberInfo member, object target) => member is PropertyInfo property
        ? Invoke(property.GetGetMethod()!, target, [])
        : ((FieldInfo)member).GetValue(target);

    /// <summary>Writes a field or property (an init accessor too), rethrowing what a setter throws.</summary>
    public static void Set(MemberInfo member, object target, object? value)
    {
        if (member is PropertyInfo property)
        {
            Invoke(property.GetSetMethod()!, target, [value]);
        }
        else
        {
            ((FieldInfo)member).SetValue(target, value);
        }
    }

    /// <summary>A new instance through the public parameterless constructor, or a struct's default value.</summary>
    public static object New(Type type, ConstructorInfo? constructor) =>
        constructor is null ? Activator.CreateInstance(type)! : Invoke(constructor, null, [])!;

    /// <summary>The default value of a type, boxed: null for a reference type or a <see cref="Nullable{T}"/>.</summary>
    public static object? Default(Type type) => type.IsValueType && Nullable.GetUnderlyingType(type) is null ? Activator.CreateInstance(type) : null;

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

    // The index of the property whose compiler-generated backing field this is, or -1.
    private static int BackedProperty(FieldInfo field, List<PropertyInfo> properties)
    {
        const string Suffix = ">k__BackingField";
        var name = field.Name;
        if (name.Length <= Suffix.Length + 1 || name[0] != '<' || !name.EndsWith(Suffix, StringComparison.Ordinal))
        {
            return -1;
        }

        var property = name.Substring(1, name.Length - Suffix.Length - 1);
        return properties.FindIndex(p => p.Name == property);
    }
}

/// <summary>The problems an analysis found, each as the generator's diagnostic ID and message; thrown together.</summary>
[RequiresUnreferencedCode(TokenReflectionContext.Unreferenced)]
[RequiresDynamicCode(TokenReflectionContext.Dynamic)]
internal sealed class MappingProblems
{
    private readonly List<string> problems = [];

    public int Count => problems.Count;

    public void Add(string id, string message) => problems.Add(id + ": " + message);

    public InvalidOperationException ToException(Type type) => new(
        "AmberIndex.Reflection cannot map '" + MappingRules.Display(type) + "': " + string.Join(" ", problems));
}
