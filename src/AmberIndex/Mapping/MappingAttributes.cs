using System;

namespace AmberIndex.Mapping;

/// <summary>
/// Asks the AmberIndex source generator to write objects of <see cref="Type"/> as tokens: put it on a <c>partial</c>
/// class (the context), which gets a <c>ToDocument</c> and an <c>Update</c> method for each such type. No reflection runs;
/// the attribute has no behavior of its own.
/// </summary>
/// <example><c>[TokenSerializable(typeof(BossEnemyAnimation))] public static partial class GameTokenContext { }</c></example>
[AttributeUsage(AttributeTargets.Class, AllowMultiple = true, Inherited = false)]
public sealed class TokenSerializableAttribute : Attribute
{
    /// <summary>Creates the attribute.</summary>
    /// <param name="type">The type whose objects the context writes.</param>
    public TokenSerializableAttribute(Type type)
    {
        Type = type;
    }

    /// <summary>Gets the type whose objects the context writes.</summary>
    public Type Type { get; }
}

/// <summary>Sets how a context turns member names into token and group names; the default keeps them as declared.</summary>
[AttributeUsage(AttributeTargets.Class, Inherited = false)]
public sealed class TokenNamingAttribute : Attribute
{
    /// <summary>Creates the attribute.</summary>
    /// <param name="policy">The naming policy.</param>
    public TokenNamingAttribute(TokenNamingPolicy policy)
    {
        Policy = policy;
    }

    /// <summary>Gets the naming policy.</summary>
    public TokenNamingPolicy Policy { get; }
}

/// <summary>How member names become token and group names. A <see cref="TokenNameAttribute"/> name and a dictionary key are never changed.</summary>
public enum TokenNamingPolicy
{
    /// <summary>The member name as declared: <c>JumpHeight</c>.</summary>
    AsDeclared,

    /// <summary>The first letter lowered: <c>jumpHeight</c>.</summary>
    CamelCase,

    /// <summary>Words in lowercase, joined by hyphens: <c>jump-height</c>.</summary>
    KebabCase,

    /// <summary>Words in lowercase, joined by underscores: <c>jump_height</c>.</summary>
    SnakeCase,
}

/// <summary>Writes a member under this token or group name instead of its own.</summary>
[AttributeUsage(AttributeTargets.Property | AttributeTargets.Field, Inherited = false)]
public sealed class TokenNameAttribute : Attribute
{
    /// <summary>Creates the attribute.</summary>
    /// <param name="name">The name; it must be valid in DTCG (spec 5.1.1), which the generator checks.</param>
    public TokenNameAttribute(string name)
    {
        Name = name;
    }

    /// <summary>Gets the name.</summary>
    public string Name { get; }
}

/// <summary>Leaves a member out: it is not written as a token or group.</summary>
[AttributeUsage(AttributeTargets.Property | AttributeTargets.Field, Inherited = false)]
public sealed class TokenIgnoreAttribute : Attribute
{
}

/// <summary>
/// Names the DTCG type a member is written as when its CLR type alone does not say, such as a <c>string</c> font name
/// written as a <c>fontFamily</c>. The generator checks that the member's type can be written as it.
/// </summary>
[AttributeUsage(AttributeTargets.Property | AttributeTargets.Field, Inherited = false)]
public sealed class TokenTypeAttribute : Attribute
{
    /// <summary>Creates the attribute.</summary>
    /// <param name="type">The DTCG type, such as <c>fontFamily</c>.</param>
    public TokenTypeAttribute(string type)
    {
        Type = type;
    }

    /// <summary>Gets the DTCG type.</summary>
    public string Type { get; }
}

/// <summary>Writes a <c>$description</c> on the member's token or group (spec 5.2.1).</summary>
[AttributeUsage(AttributeTargets.Property | AttributeTargets.Field, Inherited = false)]
public sealed class TokenDescriptionAttribute : Attribute
{
    /// <summary>Creates the attribute.</summary>
    /// <param name="description">The description.</param>
    public TokenDescriptionAttribute(string description)
    {
        Description = description;
    }

    /// <summary>Gets the description.</summary>
    public string Description { get; }
}

/// <summary>Marks the member's token or group deprecated (<c>$deprecated</c>, spec 5.2.4), with a reason or none.</summary>
[AttributeUsage(AttributeTargets.Property | AttributeTargets.Field, Inherited = false)]
public sealed class TokenDeprecatedAttribute : Attribute
{
    /// <summary>Creates the attribute without a reason: <c>$deprecated</c> is written as <c>true</c>.</summary>
    public TokenDeprecatedAttribute()
    {
    }

    /// <summary>Creates the attribute with a reason, written as the <c>$deprecated</c> string.</summary>
    /// <param name="reason">Why, and what to use instead.</param>
    public TokenDeprecatedAttribute(string reason)
    {
        Reason = reason;
    }

    /// <summary>Gets the reason, or <see langword="null"/> for none.</summary>
    public string? Reason { get; }
}

/// <summary>
/// Writes the member through a converter: a class implementing <see cref="ITokenConverter{TModel, TValue}"/> for the
/// member's type, with a public parameterless constructor. Generated code creates it with <c>new</c>.
/// </summary>
[AttributeUsage(AttributeTargets.Property | AttributeTargets.Field, Inherited = false)]
public sealed class TokenConverterAttribute : Attribute
{
    /// <summary>Creates the attribute.</summary>
    /// <param name="converterType">The converter's type.</param>
    public TokenConverterAttribute(Type converterType)
    {
        ConverterType = converterType;
    }

    /// <summary>Gets the converter's type.</summary>
    public Type ConverterType { get; }
}

/// <summary>
/// Converts between a member's type and a value AmberIndex reads and writes as a token: <see cref="double"/>
/// (<c>number</c>) or a value type such as <see cref="TokenColor"/> or <see cref="TokenDuration"/>, whose type gives the
/// token's <c>$type</c>. Writing an object (Phase 05) calls <see cref="ToToken"/>; mapping tokens into one (Phase 06)
/// calls <see cref="FromToken"/>.
/// </summary>
/// <typeparam name="TModel">The member's type, such as a consumer's color struct.</typeparam>
/// <typeparam name="TValue">The value written: <see cref="double"/> or one of the DTCG value types.</typeparam>
public interface ITokenConverter<TModel, TValue>
{
    /// <summary>Returns the value to write for <paramref name="value"/>.</summary>
    /// <param name="value">The member's value.</param>
    /// <returns>The value to write.</returns>
    TValue ToToken(TModel value);

    /// <summary>Returns the member value for a token's <paramref name="value"/>.</summary>
    /// <param name="value">The token's value.</param>
    /// <returns>The member's value.</returns>
    TModel FromToken(TValue value);
}
