using System.Collections.Generic;
using Microsoft.CodeAnalysis;

namespace LogAssertions.Generator;

/// <summary>Reads the <c>[assembly: GenerateLogDefinitions(typeof(T))]</c> attributes of an assembly.</summary>
internal static class OptIn
{
    /// <summary>The namespace of the opt-in attribute.</summary>
    private const string LogAssertionsNamespace = "LogAssertions";

    /// <summary>Returns the distinct assemblies an assembly names in <c>[assembly: GenerateLogDefinitions]</c>, in the
    /// order of the attributes, each with the location of the first attribute that names it (none for an attribute read
    /// from metadata).</summary>
    /// <param name="assembly">The assembly with the attributes: the test project's own, or a reference.</param>
    /// <returns>The assemblies and locations.</returns>
    internal static List<(IAssemblySymbol Assembly, LocationInfo? Location)> Of(IAssemblySymbol assembly)
    {
        var optIns = new List<(IAssemblySymbol Assembly, LocationInfo? Location)>();
        foreach (var attribute in assembly.GetAttributes())
        {
            if (OptedInAssembly(attribute) is { } product
                && !optIns.Exists(o => SymbolEqualityComparer.Default.Equals(o.Assembly, product)))
            {
                optIns.Add((product, LocationInfo.Of(attribute.ApplicationSyntaxReference)));
            }
        }

        return optIns;
    }

    /// <summary>Returns the assembly an assembly attribute opts in: for <c>GenerateLogDefinitions(typeof(T))</c>, the
    /// assembly that contains <c>T</c> (an array's element type). A type that does not resolve opts in nothing: its
    /// error type would name the test project.</summary>
    /// <param name="attribute">The assembly attribute.</param>
    /// <returns>The assembly, or <see langword="null"/>.</returns>
    private static IAssemblySymbol? OptedInAssembly(AttributeData attribute)
        => LoggerMessageReader.IsAttribute(attribute.AttributeClass, LogAssertionsNamespace, "GenerateLogDefinitionsAttribute")
            && attribute.ConstructorArguments.Length is 1
            && attribute.ConstructorArguments[0].Value is ITypeSymbol type
            && ElementType(type) is { TypeKind: not TypeKind.Error, ContainingAssembly: { } assembly }
            ? assembly
            : null;

    /// <summary>Returns the element type of an array type, through every rank, or the type itself: an opt-in that names
    /// <c>typeof(Order[])</c> means the assembly of <c>Order</c>.</summary>
    /// <param name="type">The type.</param>
    /// <returns>The element type.</returns>
    private static ITypeSymbol ElementType(ITypeSymbol type)
    {
        while (type is IArrayTypeSymbol array)
        {
            type = array.ElementType;
        }

        return type;
    }
}
