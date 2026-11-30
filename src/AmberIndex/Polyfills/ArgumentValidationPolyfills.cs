// T01.4.4 polyfill: the argument-check helpers ArgumentNullException.ThrowIfNull (.NET 6) and
// ArgumentException.ThrowIfNullOrEmpty (.NET 7) for the netstandard2.0 build, as C# 14 static
// extension members on the BCL exception types (the pattern dotnet/runtime uses downlevel). Call sites
// are identical on every target: net10.0 binds to the BCL members, netstandard2.0 to these. The
// exceptions thrown (type and ParamName) match the BCL; message text is the runtime's own.
#if !NET

using System.Diagnostics.CodeAnalysis;
using System.Runtime.CompilerServices;

namespace System;

/// <summary>Downlevel argument-check helpers; see the file header.</summary>
internal static class ArgumentValidationPolyfills
{
    extension(ArgumentNullException)
    {
        /// <summary>Throws an <see cref="ArgumentNullException"/> if <paramref name="argument"/> is null.</summary>
        public static void ThrowIfNull([NotNull] object? argument, [CallerArgumentExpression(nameof(argument))] string? paramName = null)
        {
            if (argument is null)
            {
                ThrowArgumentNull(paramName);
            }
        }
    }

    extension(ArgumentException)
    {
        /// <summary>
        /// Throws an <see cref="ArgumentNullException"/> if <paramref name="argument"/> is null, or an
        /// <see cref="ArgumentException"/> if it is empty.
        /// </summary>
        public static void ThrowIfNullOrEmpty([NotNull] string? argument, [CallerArgumentExpression(nameof(argument))] string? paramName = null)
        {
            if (argument is null)
            {
                ThrowArgumentNull(paramName);
            }

            if (argument.Length == 0)
            {
                ThrowArgumentEmpty(paramName);
            }
        }
    }

    [DoesNotReturn]
    private static void ThrowArgumentNull(string? paramName) => throw new ArgumentNullException(paramName);

    [DoesNotReturn]
    private static void ThrowArgumentEmpty(string? paramName) => throw new ArgumentException("The value cannot be an empty string.", paramName);
}

#endif
