using System.Collections.Immutable;
using Microsoft.CodeAnalysis;

namespace LogAssertions.Generator;

/// <summary>One <c>[LoggerMessage]</c> method the test project sees: the static text of its template, its level, and the
/// generated definition of it, when there is one.</summary>
internal sealed class TemplateDefinition
{
    /// <summary>The product assembly.</summary>
    private readonly IAssemblySymbol _product;

    /// <summary>The other product assemblies with a type whose generated class would have the same name.</summary>
    private readonly ImmutableArray<IAssemblySymbol> _rivals;

    /// <summary>Initializes the definition.</summary>
    /// <param name="type">The definitions of the type that declares the method.</param>
    /// <param name="method">The method.</param>
    /// <param name="staticText">The static text of the template.</param>
    /// <param name="usable">Whether a check can match by the definition (see <see cref="Usable"/>).</param>
    /// <param name="generatedClass">The generated class with the definition, or <see langword="null"/>.</param>
    /// <param name="rivals">The other product assemblies with a type whose generated class would have the same name.</param>
    internal TemplateDefinition(
        TypeDefinitions type,
        MethodDefinition method,
        ImmutableArray<string> staticText,
        bool usable,
        INamedTypeSymbol? generatedClass,
        ImmutableArray<IAssemblySymbol> rivals)
    {
        _product = type.Product;
        _rivals = rivals;
        MethodName = method.MethodName;
        Level = method.Level;
        Display = type.TypeDisplay + "." + method.MethodName;
        FieldDisplay = type.ClassName + "." + SourceWriter.Identifier(method.MethodName);
        MetadataName = GeneratedNames.Qualified(type.PlainNamespace, type.ClassName) + "." + method.MethodName;
        ProductName = type.Product.Identity.Name;
        StaticText = staticText;
        Usable = usable;
        GeneratedClass = generatedClass;
    }

    /// <summary>The method name, which is the name of the definition.</summary>
    internal string MethodName { get; }

    /// <summary>The level the attribute sets, or <see langword="null"/> for a method with a level parameter.</summary>
    internal int? Level { get; }

    /// <summary>The method, as a message names it.</summary>
    internal string Display { get; }

    /// <summary>The definition, as a message names it: the generated class and its field, as C# writes them.</summary>
    internal string FieldDisplay { get; }

    /// <summary>The definition by the metadata name of the generated class and the name of its field.</summary>
    internal string MetadataName { get; }

    /// <summary>The name of the product assembly.</summary>
    internal string ProductName { get; }

    /// <summary>The static text of the template.</summary>
    internal ImmutableArray<string> StaticText { get; }

    /// <summary>Whether a check can match by the definition: the generated class is there, or an opt-in would generate it.
    /// Not for a method the generator leaves out (LOGA002, LOGA003, LOGA004).</summary>
    internal bool Usable { get; }

    /// <summary>The generated class with the definition, or <see langword="null"/> when there is none.</summary>
    internal INamedTypeSymbol? GeneratedClass { get; }

    /// <summary>Returns whether a project can have this definition when it opts in the product assembly of another one too: not
    /// when that assembly has a type whose generated class has the same name, as neither is generated then (LOGA003).</summary>
    /// <param name="other">The other definition.</param>
    /// <returns><see langword="true"/> when it can.</returns>
    internal bool GoesWith(TemplateDefinition other) => !_rivals.Contains(other._product, SymbolEqualityComparer.Default);
}
