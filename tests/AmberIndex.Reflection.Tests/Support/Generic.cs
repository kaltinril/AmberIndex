using System;
using System.Linq;
using System.Reflection;
using System.Runtime.ExceptionServices;

namespace AmberIndex.Reflection.Tests.Support;

/// <summary>Calls a generic method of <see cref="TokenReflectionContext"/> for a type known only at run time, rethrowing what it throws.</summary>
internal static class Generic
{
    public static object? Call(TokenReflectionContext context, string method, Type type, params object?[] arguments)
    {
        var generic = typeof(TokenReflectionContext).GetMethods()
            .Single(m => m.Name == method && m.IsGenericMethodDefinition && m.GetParameters().Length == arguments.Length && !m.GetParameters()[0].ParameterType.IsByRef)
            .MakeGenericMethod(type);
        try
        {
            return generic.Invoke(context, arguments);
        }
        catch (TargetInvocationException exception) when (exception.InnerException is not null)
        {
            ExceptionDispatchInfo.Capture(exception.InnerException).Throw();
            throw;
        }
    }
}
