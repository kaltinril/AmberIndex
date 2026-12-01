using System;
using System.Diagnostics.CodeAnalysis;
using AmberIndex.Mapping;
using AmberIndex.Reflection.Internal;

namespace AmberIndex.Reflection;

/// <summary>
/// Writes objects as tokens and reads tokens into objects through reflection, by the same mapping rules and attributes
/// as the AmberIndex source generators (<see cref="TokenSerializableAttribute"/> and <see cref="TokenMappableAttribute"/>
/// contexts), giving the same documents and the same mapping results. For tooling that cannot run a source generator.
/// </summary>
/// <remarks>
/// <para>
/// Not for Native AOT, trimmed apps or Unity IL2CPP: reflection reads members that those toolchains may remove, so every
/// entry point is annotated <see cref="RequiresUnreferencedCodeAttribute"/> and <see cref="RequiresDynamicCodeAttribute"/>.
/// The source generators in the <c>AmberIndex.Generators</c> package are the recommended path: they run no reflection and
/// report a type the rules cannot map at compile time.
/// </para>
/// <para>
/// A type the rules cannot map (the generators' diagnostics, such as <c>AMB0501</c>) throws
/// <see cref="InvalidOperationException"/> naming each problem when first used. Problems in token content never throw:
/// they are in the <see cref="TokenMappingResult"/>, as with generated code. A context caches what it learns about each
/// type and is safe to use from several threads.
/// </para>
/// <para>
/// Members are taken in declaration order, read from metadata: public fields and auto-implemented properties in the
/// order declared, and a property with no compiler-generated backing field (a computed or hand-written property) just
/// before the next auto-implemented property declared after it, or after the type's last field when none is. A type that
/// declares a public field between such a property and the next auto-implemented property writes its tokens in a
/// different order from the generator's; declaring the field before the property, or making either one an
/// auto-implemented property, gives the same order.
/// </para>
/// </remarks>
public sealed class TokenReflectionContext
{
    internal const string Unreferenced = "AmberIndex.Reflection reads members through reflection, which trimming can remove; use the AmberIndex.Generators source generators instead.";

    internal const string Dynamic = "AmberIndex.Reflection creates generic types and calls members through reflection at run time, which Native AOT cannot compile ahead of time; use the AmberIndex.Generators source generators instead.";

    private readonly ObjectWriter writer;
    private readonly ObjectReader reader;

    /// <summary>Creates a context that keeps member names as declared and matches names exactly.</summary>
    [RequiresUnreferencedCode(Unreferenced)]
    [RequiresDynamicCode(Dynamic)]
    public TokenReflectionContext()
        : this(TokenNamingPolicy.AsDeclared, ignoreCase: false)
    {
    }

    /// <summary>Creates a context with the settings a generated context takes from its attributes.</summary>
    /// <param name="namingPolicy">How member names become token and group names, as <see cref="TokenNamingAttribute"/> sets it.</param>
    /// <param name="ignoreCase">Whether reads also match names ignoring case when no name matches exactly, as <see cref="TokenCaseInsensitiveAttribute"/> sets it.</param>
    [RequiresUnreferencedCode(Unreferenced)]
    [RequiresDynamicCode(Dynamic)]
    public TokenReflectionContext(TokenNamingPolicy namingPolicy, bool ignoreCase)
    {
        NamingPolicy = namingPolicy;
        IgnoreCase = ignoreCase;
        var converters = new ConverterCache();
        writer = new ObjectWriter(namingPolicy, converters);
        reader = new ObjectReader(namingPolicy, ignoreCase, converters);
    }

    /// <summary>Gets how member names become token and group names.</summary>
    public TokenNamingPolicy NamingPolicy { get; }

    /// <summary>Gets whether reads also match names ignoring case when no name matches exactly.</summary>
    public bool IgnoreCase { get; }

    /// <summary>
    /// Creates a context with the settings of a generated context class: its <see cref="TokenNamingAttribute"/> and
    /// <see cref="TokenCaseInsensitiveAttribute"/>, so the reflection route and the generated one read the same settings.
    /// </summary>
    /// <param name="contextType">The class that carries the attributes.</param>
    /// <returns>The context.</returns>
    /// <exception cref="ArgumentNullException"><paramref name="contextType"/> is <see langword="null"/>.</exception>
    [RequiresUnreferencedCode(Unreferenced)]
    [RequiresDynamicCode(Dynamic)]
    public static TokenReflectionContext FromAttributes(Type contextType)
    {
        if (contextType is null)
        {
            throw new ArgumentNullException(nameof(contextType));
        }

        var naming = (TokenNamingAttribute?)Attribute.GetCustomAttribute(contextType, typeof(TokenNamingAttribute), inherit: false);
        var ignoreCase = Attribute.IsDefined(contextType, typeof(TokenCaseInsensitiveAttribute), inherit: false);
        return new TokenReflectionContext(naming?.Policy ?? TokenNamingPolicy.AsDeclared, ignoreCase);
    }

    /// <summary>Writes <paramref name="value"/> as a new token document, as a generated <c>ToDocument</c> does.</summary>
    /// <typeparam name="T">The type whose members are written.</typeparam>
    /// <param name="value">The object to write.</param>
    /// <returns>A new document holding the object's members as tokens and groups.</returns>
    /// <exception cref="ArgumentNullException"><paramref name="value"/> is <see langword="null"/>.</exception>
    /// <exception cref="InvalidOperationException">The rules cannot map <typeparamref name="T"/>; the message names each problem.</exception>
    [RequiresUnreferencedCode(Unreferenced)]
    [RequiresDynamicCode(Dynamic)]
    public TokenDocument ToDocument<T>(T value)
    {
        if (value is null)
        {
            throw new ArgumentNullException(nameof(value));
        }

        var type = writer.For(typeof(T));
        var builder = new TokenDocumentBuilder();
        type.Write(builder, string.Empty, value);
        return builder.Build();
    }

    /// <summary>Updates <paramref name="document"/> from <paramref name="value"/>, changing only what differs, as a generated <c>Update</c> does.</summary>
    /// <typeparam name="T">The type whose members are written.</typeparam>
    /// <param name="document">The document to update.</param>
    /// <param name="value">The object to write.</param>
    /// <param name="options">What to do with tokens the object has no member for and with references; null for the defaults.</param>
    /// <returns>The result: the paths changed, added and removed, or why nothing was applied.</returns>
    /// <exception cref="ArgumentNullException"><paramref name="document"/> or <paramref name="value"/> is <see langword="null"/>.</exception>
    /// <exception cref="InvalidOperationException">The rules cannot map <typeparamref name="T"/>; the message names each problem.</exception>
    [RequiresUnreferencedCode(Unreferenced)]
    [RequiresDynamicCode(Dynamic)]
    public TokenUpdateResult Update<T>(TokenDocument document, T value, TokenUpdateOptions? options = null)
    {
        if (document is null)
        {
            throw new ArgumentNullException(nameof(document));
        }

        return document.UpdateFrom(ToDocument(value), options);
    }

    /// <summary>Reads <paramref name="target"/>'s members from the tokens below <paramref name="basePath"/>, as a generated <c>Populate</c> does; a member with no token keeps its value.</summary>
    /// <typeparam name="T">The class whose members are read.</typeparam>
    /// <param name="target">The object to fill.</param>
    /// <param name="set">The token set to read.</param>
    /// <param name="basePath">The dot path of the group the members are read from; empty for the root group.</param>
    /// <returns>What was read, what did not match and the problems; problems in the tokens never throw.</returns>
    /// <exception cref="ArgumentNullException">An argument is <see langword="null"/>.</exception>
    /// <exception cref="InvalidOperationException">The rules cannot map <typeparamref name="T"/>; the message names each problem.</exception>
    [RequiresUnreferencedCode(Unreferenced)]
    [RequiresDynamicCode(Dynamic)]
    public TokenMappingResult Populate<T>(T target, TokenSet set, string basePath)
        where T : class
    {
        if (target is null)
        {
            throw new ArgumentNullException(nameof(target));
        }

        Check(set, basePath);
        return Read(reader.For(typeof(T)), target, set, basePath, null);
    }

    /// <summary>Reads a struct's members from the tokens below <paramref name="basePath"/>, as a generated <c>Populate</c> does; a member with no token keeps its value.</summary>
    /// <typeparam name="T">The struct whose members are read.</typeparam>
    /// <param name="target">The value to fill.</param>
    /// <param name="set">The token set to read.</param>
    /// <param name="basePath">The dot path of the group the members are read from; empty for the root group.</param>
    /// <returns>What was read, what did not match and the problems; problems in the tokens never throw.</returns>
    /// <exception cref="ArgumentNullException"><paramref name="set"/> or <paramref name="basePath"/> is <see langword="null"/>.</exception>
    /// <exception cref="InvalidOperationException">The rules cannot map <typeparamref name="T"/>; the message names each problem.</exception>
    [RequiresUnreferencedCode(Unreferenced)]
    [RequiresDynamicCode(Dynamic)]
    public TokenMappingResult Populate<T>(ref T target, TokenSet set, string basePath)
        where T : struct
    {
        Check(set, basePath);
        object boxed = target;
        var result = Read(reader.For(typeof(T)), boxed, set, basePath, null);
        target = (T)boxed;
        return result;
    }

    /// <summary>Creates a <typeparamref name="T"/> from the tokens below <paramref name="basePath"/>, as a generated <c>Create</c> does; a member with no token keeps its default.</summary>
    /// <typeparam name="T">The type to create.</typeparam>
    /// <param name="set">The token set to read.</param>
    /// <param name="basePath">The dot path of the group the members are read from; empty for the root group.</param>
    /// <param name="value">The new object.</param>
    /// <returns>What was read, what did not match and the problems; problems in the tokens never throw.</returns>
    /// <exception cref="ArgumentNullException"><paramref name="set"/> or <paramref name="basePath"/> is <see langword="null"/>.</exception>
    /// <exception cref="InvalidOperationException">
    /// The rules cannot map <typeparamref name="T"/>, or it has no constructor a creation can use (the generator's
    /// <c>AMB0610</c>: no public parameterless constructor and no public constructor whose parameters all match mapped members).
    /// </exception>
    [RequiresUnreferencedCode(Unreferenced)]
    [RequiresDynamicCode(Dynamic)]
    public TokenMappingResult Create<T>(TokenSet set, string basePath, out T value)
    {
        Check(set, basePath);
        var type = reader.For(typeof(T));
        if (!type.CanCreate)
        {
            throw new InvalidOperationException("AMB0610: The type '" + MappingRules.Display(typeof(T)) + "' has no public parameterless constructor and no public constructor whose parameters all match mapped members, so it cannot be created; populate an instance instead.");
        }

        var scope = set.Scope(basePath);
        var c = new TokenMappingCollector(null);
        value = (T)reader.Create(type, set, scope, 0, ref c);
        return c.ToResult(type.Shape, scope);
    }

    /// <summary>
    /// Populates <paramref name="target"/>, then after each change to <paramref name="set"/> reads again the members whose
    /// tokens changed, on the thread that changed it, until the binding is disposed, as a generated <c>Bind</c> does.
    /// </summary>
    /// <typeparam name="T">The class whose members are read.</typeparam>
    /// <param name="target">The object to keep up to date.</param>
    /// <param name="set">The token set to follow.</param>
    /// <param name="basePath">The dot path of the group the members are read from; empty for the root group.</param>
    /// <returns>The binding; dispose it to stop following the set.</returns>
    /// <exception cref="ArgumentNullException">An argument is <see langword="null"/>.</exception>
    /// <exception cref="InvalidOperationException">The rules cannot map <typeparamref name="T"/>; the message names each problem.</exception>
    [RequiresUnreferencedCode(Unreferenced)]
    [RequiresDynamicCode(Dynamic)]
    public TokenBinding Bind<T>(T target, TokenSet set, string basePath)
        where T : class
    {
        var initial = Populate(target, set, basePath);
        var type = reader.For(typeof(T));
        return new TokenBinding(set, e => Read(type, target, set, basePath, e), initial);
    }

    private static void Check(TokenSet set, string basePath)
    {
        if (set is null)
        {
            throw new ArgumentNullException(nameof(set));
        }

        if (basePath is null)
        {
            throw new ArgumentNullException(nameof(basePath));
        }
    }

    // One mapping of the whole type, or (with a change) of only the members whose tokens it touched.
    private TokenMappingResult Read(ObjectReader.ReadType type, object target, TokenSet set, string basePath, TokenSetChangedEventArgs? changes)
    {
        var scope = set.Scope(basePath);
        var c = new TokenMappingCollector(changes);
        reader.Read(type, target, set, scope, 0, ref c);
        return c.ToResult(type.Shape, scope);
    }
}
