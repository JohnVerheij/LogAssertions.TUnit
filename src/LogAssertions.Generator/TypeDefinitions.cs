using System.Collections.Immutable;
using Microsoft.CodeAnalysis;

namespace LogAssertions.Generator;

/// <summary>The definitions of one type, and the name and namespace of the class generated for them.</summary>
internal sealed class TypeDefinitions
{
    /// <summary>Initializes the definitions.</summary>
    /// <param name="product">The product assembly that declares the type.</param>
    /// <param name="ns">The namespace as C# writes it, or <see langword="null"/> for the global namespace.</param>
    /// <param name="plainNamespace">The namespace without keyword escapes, as metadata has it, or <see langword="null"/>.</param>
    /// <param name="className">The generated class name.</param>
    /// <param name="typeDisplay">The type, as C# displays it.</param>
    /// <param name="methods">The definitions, ordered by method name.</param>
    /// <param name="leftOut">The methods that get no definition (LOGA002, LOGA004).</param>
    /// <param name="optInLocation">The location of the opt-in attribute of the type's assembly.</param>
    /// <param name="recordsShareKeys">Whether every record of a definition carries the same keys.</param>
    /// <param name="listsAll">Whether the class gets the <c>All</c> list.</param>
    internal TypeDefinitions(
        IAssemblySymbol product,
        string? ns,
        string? plainNamespace,
        string className,
        string typeDisplay,
        ImmutableArray<MethodDefinition> methods,
        ImmutableArray<MethodDefinition> leftOut,
        LocationInfo? optInLocation,
        bool recordsShareKeys,
        bool listsAll)
    {
        Product = product;
        RecordsShareKeys = recordsShareKeys;
        ListsAll = listsAll;
        OptInLocation = optInLocation;
        Namespace = ns;
        PlainNamespace = plainNamespace;
        ClassName = className;
        TypeDisplay = typeDisplay;
        Methods = methods;
        LeftOut = leftOut;
    }

    /// <summary>The product assembly that declares the type. The definitions live only within one scan: a generation
    /// result holds no symbol.</summary>
    internal IAssemblySymbol Product { get; }

    /// <summary>The namespace as C# writes it, or <see langword="null"/> for the global namespace.</summary>
    internal string? Namespace { get; }

    /// <summary>The namespace without keyword escapes, as metadata has it, or <see langword="null"/>.</summary>
    internal string? PlainNamespace { get; }

    /// <summary>The generated class name.</summary>
    internal string ClassName { get; }

    /// <summary>The type, as C# displays it.</summary>
    internal string TypeDisplay { get; }

    /// <summary>The definitions, ordered by method name.</summary>
    internal ImmutableArray<MethodDefinition> Methods { get; }

    /// <summary>The methods that get no definition, as two share a name (LOGA002) or one is named like the generated class
    /// (LOGA004).</summary>
    internal ImmutableArray<MethodDefinition> LeftOut { get; }

    /// <summary>The location of the opt-in attribute of the type's assembly, for its diagnostics.</summary>
    internal LocationInfo? OptInLocation { get; }

    /// <summary>Whether every record of a definition carries the same keys: false for a product compiled by the logging
    /// generator of Microsoft.Extensions.Telemetry, which can leave out a <c>[LogProperties]</c> property that is
    /// <see langword="null"/>, so the records of one method can carry different keys.</summary>
    internal bool RecordsShareKeys { get; }

    /// <summary>Whether the class gets the <c>All</c> list of its definitions: not when a method is named <c>All</c>
    /// (LOGA005).</summary>
    internal bool ListsAll { get; }
}
