using System;
using System.Collections.Immutable;
using System.Linq;
using Microsoft.CodeAnalysis;

namespace LogAssertions.Generator;

/// <summary>One <c>[LoggerMessage]</c> method the test project sees: the static text of its template, its level, and the
/// generated definition of it, when there is one.</summary>
internal sealed class TemplateDefinition
{
    /// <summary>The product assembly.</summary>
    private readonly IAssemblySymbol _product;

    /// <summary>The values its records are known to carry: the key of each, and the type of its parameter. With the generator
    /// of Microsoft.Extensions.Telemetry these are the ones the template names. It can log any other one under another key
    /// (<c>[TagName]</c>), which the compiled product does not show.</summary>
    private readonly ImmutableArray<(string Name, ITypeSymbol Type)> _values;

    /// <summary>Whether its records carry no other keys: not known for a product that the generator of
    /// Microsoft.Extensions.Telemetry compiled (see <see cref="TypeDefinitions.RecordsShareKeys"/>).</summary>
    private readonly bool _knowsKeys;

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
        _knowsKeys = type.RecordsShareKeys;
        _values = _knowsKeys ? method.Placeholders : NamedByTheTemplate(method);
        TakesException = method.TakesException;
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

    /// <summary>Whether a record of the method can have an exception.</summary>
    internal bool TakesException { get; }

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

    /// <summary>Returns whether a record of the method can carry a value under a key. A key can start with an <c>@</c> that
    /// the compiled product does not show (see <see cref="MethodPlaceholders"/>), so the name without it is enough.</summary>
    /// <param name="key">The key.</param>
    /// <returns><see langword="false"/> when none of its records does.</returns>
    internal bool CanCarry(string key) => !Lacks(key) || Carries(MethodPlaceholders.WithoutAt(key));

    /// <summary>Returns whether the records of the method carry no value under exactly this key, as far as the compiled product
    /// shows.</summary>
    /// <param name="key">The key.</param>
    /// <returns><see langword="false"/> when they do, or when it is not known which keys they have.</returns>
    internal bool Lacks(string key) => _knowsKeys && !Carries(key);

    /// <summary>Returns the type of the value that the records of the method carry under a key, by its message and its
    /// parameters.</summary>
    /// <param name="key">The key.</param>
    /// <returns>The type, or <see langword="null"/> when none carries one, or when it is not known.</returns>
    internal ITypeSymbol? TypeOf(string key) => _values.FirstOrDefault(value => string.Equals(value.Name, key, StringComparison.Ordinal)).Type;

    /// <summary>Returns the values of a method that its template names, compiled by the generator of
    /// Microsoft.Extensions.Telemetry: their key is the name in the template, also with a <c>[TagName]</c>.</summary>
    /// <param name="method">The method.</param>
    /// <returns>These values.</returns>
    private static ImmutableArray<(string Name, ITypeSymbol Type)> NamedByTheTemplate(MethodDefinition method)
    {
        var names = MethodPlaceholders.TemplateNames(method.Template, trim: true);
        return method.Placeholders.RemoveAll(value => !names.Contains(value.Name));
    }

    /// <summary>Returns whether the records of the method carry a value under a key.</summary>
    /// <param name="key">The key.</param>
    /// <returns><see langword="false"/> when none does, or when it is not known.</returns>
    private bool Carries(string key) => TypeOf(key) is not null;

    /// <summary>Returns whether a project can have this definition when it opts in the product assembly of another one too: not
    /// when that assembly has a type whose generated class has the same name, as neither is generated then (LOGA003).</summary>
    /// <param name="other">The other definition.</param>
    /// <returns><see langword="true"/> when it can.</returns>
    internal bool GoesWith(TemplateDefinition other) => !_rivals.Contains(other._product, SymbolEqualityComparer.Default);
}
