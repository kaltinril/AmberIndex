using System;
using System.Linq;
using System.Reflection;
using Shouldly;
using Xunit;

namespace AmberIndex.Reflection.Tests;

/// <summary>
/// Phase 20, T20.1.2 and T20.3.1: every public entry point warns a trimming or Native AOT consumer, on every target
/// (the netstandard2.0 asset carries internal copies of the attributes, which the trim tools match by name), and the core
/// never references the package.
/// </summary>
public sealed class PackageTests
{
    private static readonly Assembly Package = typeof(TokenReflectionContext).Assembly;

    [Fact]
    public void Every_public_method_and_constructor_requires_unreferenced_and_dynamic_code()
    {
        var entryPoints = Package.GetExportedTypes()
            .SelectMany(t => t.GetMembers(BindingFlags.Public | BindingFlags.Instance | BindingFlags.Static | BindingFlags.DeclaredOnly))
            .Where(m => m is ConstructorInfo || (m is MethodInfo method && !method.IsSpecialName))
            .ToList();

        entryPoints.Count.ShouldBeGreaterThan(5);
        foreach (var member in entryPoints)
        {
            var names = member.GetCustomAttributesData().Select(a => a.AttributeType.FullName).ToList();
            names.ShouldContain("System.Diagnostics.CodeAnalysis.RequiresUnreferencedCodeAttribute", member.DeclaringType + "." + member);
            names.ShouldContain("System.Diagnostics.CodeAnalysis.RequiresDynamicCodeAttribute", member.DeclaringType + "." + member);
        }
    }

    [Fact]
    public void The_core_does_not_reference_the_package()
    {
        typeof(TokenDocument).Assembly.GetReferencedAssemblies().Select(a => a.Name).ShouldNotContain("AmberIndex.Reflection");
        Package.GetReferencedAssemblies().Select(a => a.Name).ShouldContain("AmberIndex");
    }
}
