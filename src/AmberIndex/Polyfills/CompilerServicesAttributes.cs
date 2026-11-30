// T01.4.4 polyfill: compiler-required types from System.Runtime.CompilerServices (.NET Core 3.0 /
// .NET 5) for the netstandard2.0 build, internal and in the BCL namespace. IsExternalInit enables
// `init` accessors and records; CallerArgumentExpressionAttribute feeds the argument-check helpers.
#if !NET

using System.ComponentModel;

namespace System.Runtime.CompilerServices;

/// <summary>Reserved for the compiler to track metadata for <c>init</c> accessors.</summary>
[EditorBrowsable(EditorBrowsableState.Never)]
internal static class IsExternalInit
{
}

/// <summary>Indicates that a parameter captures the expression passed for another parameter as a string.</summary>
[AttributeUsage(AttributeTargets.Parameter, AllowMultiple = false, Inherited = false)]
internal sealed class CallerArgumentExpressionAttribute : Attribute
{
    /// <summary>Initializes the attribute with the name of the targeted parameter.</summary>
    public CallerArgumentExpressionAttribute(string parameterName) => ParameterName = parameterName;

    /// <summary>Gets the name of the targeted parameter.</summary>
    public string ParameterName { get; }
}

#endif
