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
    /// Returns the class generated for <paramref name="type"/>: the only type of that name the test project sees, in an
    /// assembly that opts in the product assembly of <paramref name="type"/> itself. Two types of the name are ambiguous
    /// in code, and one in an assembly without that opt-in is another product's, or not a generated class.
    /// </summary>
    /// <param name="compilation">The compilation of the test project.</param>
    /// <param name="type">The definitions of the product type.</param>
    /// <returns>The class, or <see langword="null"/>.</returns>
    internal static INamedTypeSymbol? Of(Compilation compilation, TypeDefinitions type)
    {
        var visible = Visible(compilation, GeneratedNames.Qualified(type.PlainNamespace, type.ClassName));
        return visible.Length is 1
            && OptIn.Of(visible[0].ContainingAssembly).Exists(o => o.Assembly.Identity.Equals(type.Product.Identity))
            ? visible[0]
            : null;
    }

    /// <summary>
    /// Returns the referenced assembly whose generated class serves for <paramref name="type"/>: it has a definition for
    /// each method the test project would generate one for. A class with fewer (the utilities do not see the product's
    /// internals, or were built against an older product) does not serve.
    /// </summary>
    /// <param name="compilation">The compilation of the test project, without generated sources.</param>
    /// <param name="type">The definitions the test project would generate.</param>
    /// <returns>The assembly, or <see langword="null"/>.</returns>
    internal static IAssemblySymbol? SharedBy(Compilation compilation, TypeDefinitions type)
        => Of(compilation, type) is { } existing
            && !SymbolEqualityComparer.Default.Equals(existing.ContainingAssembly, compilation.Assembly)
            && type.Methods.All(method => HasDefinition(existing, method.MethodName))
            ? existing.ContainingAssembly
            : null;

    /// <summary>Returns the types with the given full name that the test project sees: its own, and the accessible ones of
    /// its references.</summary>
    /// <param name="compilation">The compilation of the test project.</param>
    /// <param name="fullName">The full name, its namespace in plain identifiers.</param>
    /// <returns>The types.</returns>
    internal static INamedTypeSymbol[] Visible(Compilation compilation, string fullName)
        => [.. compilation.GetTypesByMetadataName(fullName).Where(type => compilation.IsSymbolAccessibleWithin(type, compilation.Assembly))];

    /// <summary>Returns whether a class has the definition of a method, as the generator writes it: a public static field
    /// of type <c>LogDefinition</c> named after the method.</summary>
    /// <param name="type">The class.</param>
    /// <param name="methodName">The method name.</param>
    /// <returns><see langword="true"/> when it has.</returns>
    internal static bool HasDefinition(INamedTypeSymbol type, string methodName)
        => type.GetMembers(methodName).Any(static member => member is IFieldSymbol { IsStatic: true, DeclaredAccessibility: Accessibility.Public } field
            && string.Equals(field.Type.ToDisplayString(), "LogAssertions.LogDefinition", StringComparison.Ordinal));
}
