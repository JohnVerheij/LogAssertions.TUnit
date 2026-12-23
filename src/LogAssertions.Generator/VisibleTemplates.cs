using System;
using System.Collections.Generic;
using System.Collections.Immutable;
using System.Linq;
using System.Threading;
using Microsoft.CodeAnalysis;

namespace LogAssertions.Generator;

/// <summary>Finds the message templates a test project can match by definition.</summary>
internal static class VisibleTemplates
{
    /// <summary>
    /// Returns every <c>[LoggerMessage]</c> method with a message that the project sees, in the assemblies it opts in with
    /// <c>[assembly: GenerateLogDefinitions]</c>, in the referenced ones that name it in <c>InternalsVisibleTo</c>, and in
    /// the ones those opt in, whose generated classes they share. Other references are not read: a public log method is
    /// rare, and the framework alone brings over a hundred assemblies.
    /// </summary>
    /// <param name="compilation">The compilation of the test project, with the generated classes.</param>
    /// <param name="cancellationToken">Cancels the scan.</param>
    /// <returns>The methods, those without a definition included.</returns>
    internal static ImmutableArray<TemplateDefinition> Of(Compilation compilation, CancellationToken cancellationToken)
    {
        var optedIn = OptedInBy(compilation.Assembly).ToList();
        var friends = compilation.SourceModule.ReferencedAssemblySymbols.Where(assembly => assembly.GivesAccessTo(compilation.Assembly)).ToList();

        // The generator reports the diagnostics of this scan at the opt-in attribute.
        var diagnostics = ImmutableArray.CreateBuilder<DiagnosticInfo>();
        var types = optedIn.Concat(friends).Concat(friends.SelectMany(OptedInBy)).Distinct<IAssemblySymbol>(SymbolEqualityComparer.Default)
            .SelectMany(assembly => DefinitionScanner.TypesOf(compilation, assembly, location: null, diagnostics, cancellationToken));

        var templates = ImmutableArray.CreateBuilder<TemplateDefinition>();
        foreach (var sameClass in types.GroupBy(static type => GeneratedNames.Qualified(type.PlainNamespace, type.ClassName), StringComparer.Ordinal))
        {
            // Two types that would generate the same class get none (LOGA003): an opt-in does not help two of one assembly, nor
            // do two opt-ins one of each.
            var products = sameClass.Where(static type => type.Methods.Length > 0).Select(static type => type.Product).ToList();
            foreach (var type in sameClass)
            {
                var rivals = products.Where(product => !SymbolEqualityComparer.Default.Equals(product, type.Product)).ToImmutableArray();
                var canOptIn = !optedIn.Contains(type.Product, SymbolEqualityComparer.Default) && products.Count - rivals.Length is 1;
                Add(templates, compilation, type, canOptIn, rivals);
            }
        }

        return templates.ToImmutable();
    }

    /// <summary>Returns the product assemblies an assembly opts in.</summary>
    /// <param name="assembly">The assembly with the attributes.</param>
    /// <returns>The product assemblies.</returns>
    private static IEnumerable<IAssemblySymbol> OptedInBy(IAssemblySymbol assembly) => OptIn.Of(assembly).Select(static o => o.Assembly);

    /// <summary>Adds the methods of one type that have a message.</summary>
    /// <param name="templates">Receives them.</param>
    /// <param name="compilation">The compilation of the test project.</param>
    /// <param name="type">The definitions of the type.</param>
    /// <param name="canOptIn">Whether an opt-in the project does not have yet would generate the class of the type, when its
    /// name is free.</param>
    /// <param name="rivals">The other product assemblies with a type that would generate a class of the same name.</param>
    private static void Add(
        ImmutableArray<TemplateDefinition>.Builder templates,
        Compilation compilation,
        TypeDefinitions type,
        bool canOptIn,
        ImmutableArray<IAssemblySymbol> rivals)
    {
        var generatedClass = GeneratedClass.Of(compilation, type);
        var canGenerate = canOptIn && !DefinitionScanner.IsTaken(compilation, GeneratedNames.Qualified(type.PlainNamespace, type.ClassName));
        foreach (var method in type.Methods)
        {
            var hasDefinition = generatedClass is not null && GeneratedClass.HasDefinition(generatedClass, type, method);
            Add(templates, type, method, usable: hasDefinition || canGenerate, hasDefinition ? generatedClass : null, rivals);
        }

        foreach (var method in type.LeftOut)
        {
            Add(templates, type, method, usable: false, generatedClass: null, rivals);
        }
    }

    /// <summary>Adds one method, when it has a message.</summary>
    /// <param name="templates">Receives it.</param>
    /// <param name="type">The definitions of the type.</param>
    /// <param name="method">The method.</param>
    /// <param name="usable">Whether a check can match by its definition.</param>
    /// <param name="generatedClass">The generated class with its definition, or <see langword="null"/>.</param>
    /// <param name="rivals">The other product assemblies with a type that would generate a class of the same name.</param>
    private static void Add(
        ImmutableArray<TemplateDefinition>.Builder templates,
        TypeDefinitions type,
        MethodDefinition method,
        bool usable,
        INamedTypeSymbol? generatedClass,
        ImmutableArray<IAssemblySymbol> rivals)
    {
        if (method.Template is { } template)
            templates.Add(new TemplateDefinition(type, method, StaticText.Of(template), usable, generatedClass, rivals));
    }
}
