using System;
using System.Linq;
using Microsoft.CodeAnalysis;

namespace LogAssertions.Generator;

/// <summary>
/// Finds the generated class of a product type among the types a test project sees: its own, or the one of a referenced
/// test-utilities assembly that shares it (the utilities name the project in <c>InternalsVisibleTo</c>). A class of the
/// same name of its own would clash with a shared one, so the generator writes none.
/// </summary>
internal static class GeneratedClass
{
    /// <summary>
    /// Returns the class with the name of the one generated for <paramref name="type"/>, when the test project sees one of
    /// that name only: two are ambiguous in code. Its fields tell whether it is a generated class of that type as it is now
    /// (<see cref="HasDefinition"/>).
    /// </summary>
    /// <param name="compilation">The compilation of the test project.</param>
    /// <param name="type">The definitions of the product type.</param>
    /// <returns>The class, or <see langword="null"/>.</returns>
    internal static INamedTypeSymbol? Of(Compilation compilation, TypeDefinitions type)
    {
        var visible = Visible(compilation, GeneratedNames.Qualified(type.PlainNamespace, type.ClassName));
        return visible.Length is 1 ? visible[0] : null;
    }

    /// <summary>
    /// Returns the referenced assembly whose generated class serves for <paramref name="type"/>: it has the definitions the
    /// test project would generate, no fewer and no more, so its <c>All</c> list is the same too. A class of utilities that
    /// see other methods of the product does not serve, nor does one of utilities that were built against another build of
    /// it. The test project cannot tell a method that only the utilities see from one that the product no longer has.
    /// </summary>
    /// <param name="compilation">The compilation of the test project, without generated sources.</param>
    /// <param name="type">The definitions the test project would generate.</param>
    /// <returns>The assembly, or <see langword="null"/>.</returns>
    internal static IAssemblySymbol? SharedBy(Compilation compilation, TypeDefinitions type)
        => Of(compilation, type) is { } existing
            && !SymbolEqualityComparer.Default.Equals(existing.ContainingAssembly, compilation.Assembly)
            && type.Methods.All(method => HasDefinition(existing, type, method))
            && existing.GetMembers().All(member => DefinitionVersion.On(member) is null || type.Methods.Any(method => string.Equals(method.MethodName, member.Name, StringComparison.Ordinal)))
            ? existing.ContainingAssembly
            : null;

    /// <summary>Returns the types with the given full name that the test project sees: its own, and the accessible ones of
    /// its references.</summary>
    /// <param name="compilation">The compilation of the test project.</param>
    /// <param name="fullName">The full name, its namespace in plain identifiers.</param>
    /// <returns>The types.</returns>
    internal static INamedTypeSymbol[] Visible(Compilation compilation, string fullName)
        => [.. compilation.GetTypesByMetadataName(fullName).Where(type => compilation.IsSymbolAccessibleWithin(type, compilation.Assembly))];

    /// <summary>Returns whether a class has the definition of a method as the method is now: a field named after the method,
    /// with the version the generator gives it.</summary>
    /// <param name="existing">The class.</param>
    /// <param name="type">The definitions of the type that declares the method.</param>
    /// <param name="method">The method.</param>
    /// <returns><see langword="true"/> when it has.</returns>
    internal static bool HasDefinition(INamedTypeSymbol existing, TypeDefinitions type, MethodDefinition method)
        => existing.GetMembers(method.MethodName).Any(member => string.Equals(DefinitionVersion.On(member), DefinitionVersion.Of(type, method), StringComparison.Ordinal));
}
