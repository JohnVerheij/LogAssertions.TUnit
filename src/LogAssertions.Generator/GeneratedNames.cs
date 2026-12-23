using System.Collections.Generic;
using System.Globalization;
using Microsoft.CodeAnalysis;

namespace LogAssertions.Generator;

/// <summary>The names of what the generator writes: the class of a type, and the file (hint) name of a class.</summary>
internal static class GeneratedNames
{
    /// <summary>Returns the generated class name of a type: its name and the names of its containing types joined by
    /// <c>_</c>, a generic type's number of type parameters after a <c>_</c>, and <c>LogDefinitions</c>.</summary>
    /// <param name="type">The type.</param>
    /// <returns>The class name.</returns>
    internal static string ClassName(INamedTypeSymbol type)
    {
        var parts = new Stack<string>();
        for (var current = type; current is not null; current = current.ContainingType)
        {
            parts.Push(current.Arity > 0 ? current.Name + "_" + current.Arity.ToString(CultureInfo.InvariantCulture) : current.Name);
        }

        return string.Join("_", parts) + "LogDefinitions";
    }

    /// <summary>Returns a namespace's name without keyword escapes (<c>Edge.event</c> for <c>Edge.@event</c>), as metadata
    /// has it.</summary>
    /// <param name="ns">The namespace, not the global one.</param>
    /// <returns>The name.</returns>
    internal static string PlainName(INamespaceSymbol ns)
    {
        var parts = new Stack<string>();
        for (var current = ns; !current.IsGlobalNamespace; current = current.ContainingNamespace)
        {
            parts.Push(current.Name);
        }

        return string.Join(".", parts);
    }

    /// <summary>Returns a class name qualified with its namespace.</summary>
    /// <param name="ns">The namespace, or <see langword="null"/> for the global namespace.</param>
    /// <param name="className">The class name.</param>
    /// <returns>The qualified name.</returns>
    internal static string Qualified(string? ns, string className)
        => ns is null ? className : ns + "." + className;

    /// <summary>
    /// Returns a hint name for a generated class that no other class of the run has, ignoring case: the class name, the
    /// hash of its namespace in eight hexadecimal digits (<c>OrderLogLogDefinitions.3f2a91c0.g.cs</c>; none for the global
    /// namespace), and a number on a clash (two type names that differ only in case, or two namespaces with one hash).
    /// The compiler writes the source to a file of this name when a project emits generated files, under a folder per
    /// generator, so the name leaves out the namespace: with it, a long one made a path longer than the 260 characters
    /// many Windows tools take.
    /// </summary>
    /// <param name="type">The definitions of the type.</param>
    /// <param name="taken">The hint names given so far; receives this one.</param>
    /// <returns>The hint name.</returns>
    internal static string Hint(TypeDefinitions type, HashSet<string> taken)
    {
        var stem = type.PlainNamespace is null
            ? type.ClassName
            : type.ClassName + "." + EventIdHash.Bits(type.PlainNamespace).ToString("x8", CultureInfo.InvariantCulture);
        var hint = stem + ".g.cs";
        var number = 1;
        while (!taken.Add(hint))
        {
            number++;
            hint = stem + "." + number.ToString(CultureInfo.InvariantCulture) + ".g.cs";
        }

        return hint;
    }
}
