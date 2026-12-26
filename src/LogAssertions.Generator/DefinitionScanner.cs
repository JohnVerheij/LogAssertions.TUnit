using System;
using System.Collections.Generic;
using System.Collections.Immutable;
using System.Linq;
using System.Threading;
using Microsoft.CodeAnalysis;

namespace LogAssertions.Generator;

/// <summary>Finds the <c>[LoggerMessage]</c> methods of the opted-in assemblies and builds the generation result.</summary>
internal static class DefinitionScanner
{
    /// <summary>The name of the list of every definition of a generated class.</summary>
    internal const string AllListName = "All";

    /// <summary>The namespace display that names a namespace without the <c>global::</c> prefix.</summary>
    private static readonly SymbolDisplayFormat NamespaceFormat =
        SymbolDisplayFormat.FullyQualifiedFormat.WithGlobalNamespaceStyle(SymbolDisplayGlobalNamespaceStyle.Omitted);

    /// <summary>Scans the assemblies <paramref name="compilation"/> opts in and returns what to generate.</summary>
    /// <param name="compilation">The compilation of the test project.</param>
    /// <param name="cancellationToken">Cancels the scan.</param>
    /// <returns>The sources and diagnostics.</returns>
    internal static GenerationResult Scan(Compilation compilation, CancellationToken cancellationToken)
    {
        var optIns = OptIn.Of(compilation.Assembly);
        if (optIns.Count is 0)
            return GenerationResult.Empty;

        var diagnostics = ImmutableArray.CreateBuilder<DiagnosticInfo>();
        var types = new List<TypeDefinitions>();
        foreach (var (assembly, location) in optIns)
        {
            var found = TypesOf(compilation, assembly, location, diagnostics, cancellationToken);
            if (found.Count is 0)
                diagnostics.Add(new DiagnosticInfo(GeneratorDiagnostics.NoVisibleMethods.Id, location, assembly.Identity.Name));

            types.AddRange(found.Where(static t => t.Methods.Length > 0));
        }

        return new GenerationResult(Sources(compilation, types, diagnostics), diagnostics.ToImmutable());
    }

    /// <summary>Returns the definitions of every type of an assembly with <c>[LoggerMessage]</c> methods the test project
    /// sees.</summary>
    /// <param name="compilation">The compilation of the test project.</param>
    /// <param name="assembly">The product assembly.</param>
    /// <param name="location">The location of its opt-in attribute, for the diagnostics.</param>
    /// <param name="diagnostics">Receives the diagnostics.</param>
    /// <param name="cancellationToken">Cancels the scan.</param>
    /// <returns>The definitions, one per type (possibly none left after LOGA002 and LOGA004).</returns>
    internal static List<TypeDefinitions> TypesOf(
        Compilation compilation,
        IAssemblySymbol assembly,
        LocationInfo? location,
        ImmutableArray<DiagnosticInfo>.Builder diagnostics,
        CancellationToken cancellationToken)
    {
        var scan = new AssemblyScan(
            ProductLogging.Of(assembly),
            SymbolEqualityComparer.Default.Equals(assembly, compilation.Assembly),
            assembly.GivesAccessTo(compilation.Assembly),
            location,
            diagnostics);
        CollectNamespace(assembly.GlobalNamespace, scan, cancellationToken);
        return scan.Found;
    }

    /// <summary>Writes one source per generated class, leaving out two types that would generate the same class
    /// (LOGA003), a class a referenced test assembly already generated for the same type (LOGA006), and a class whose name
    /// a type the compilation sees or a namespace already has, or one of whose enclosing namespaces a type has
    /// (LOGA004).</summary>
    /// <param name="compilation">The compilation of the test project, without generated sources.</param>
    /// <param name="types">The definitions of every type.</param>
    /// <param name="diagnostics">Receives the diagnostics.</param>
    /// <returns>The sources.</returns>
    private static ImmutableArray<GeneratedSource> Sources(
        Compilation compilation,
        List<TypeDefinitions> types,
        ImmutableArray<DiagnosticInfo>.Builder diagnostics)
    {
        var sources = ImmutableArray.CreateBuilder<GeneratedSource>();
        var hintNames = new HashSet<string>(StringComparer.OrdinalIgnoreCase);
        var shared = new List<(TypeDefinitions Type, IAssemblySymbol Assembly)>();
        foreach (var group in types
            .GroupBy(static t => GeneratedNames.Qualified(t.Namespace, t.ClassName), StringComparer.Ordinal)
            .OrderBy(static g => g.Key, StringComparer.Ordinal))
        {
            var members = group.ToArray();
            var type = members[0];
            if (members.Length > 1)
            {
                diagnostics.Add(new DiagnosticInfo(
                    GeneratorDiagnostics.DuplicateClassName.Id, type.OptInLocation, type.TypeDisplay, members[1].TypeDisplay, group.Key));
            }
            else if (GeneratedClass.SharedBy(compilation, type) is { } assembly)
            {
                shared.Add((type, assembly));
            }
            else if (IsTaken(compilation, GeneratedNames.Qualified(type.PlainNamespace, type.ClassName)))
            {
                diagnostics.Add(new DiagnosticInfo(GeneratorDiagnostics.NameTaken.Id, type.OptInLocation, group.Key, type.TypeDisplay));
            }
            else
            {
                sources.Add(new GeneratedSource(GeneratedNames.Hint(type, hintNames), SourceWriter.Write(type)));
                if (!type.ListsAll)
                {
                    diagnostics.Add(new DiagnosticInfo(
                        GeneratorDiagnostics.AllListTaken.Id, type.OptInLocation, type.TypeDisplay, type.ClassName));
                }
            }
        }

        ReportShared(shared, types, diagnostics);
        return sources.ToImmutable();
    }

    /// <summary>Reports the classes that come from a referenced test assembly (LOGA006): one info per product assembly and
    /// test assembly, at the opt-in attribute, saying for how many of the product assembly's types.</summary>
    /// <param name="shared">The types whose class a referenced assembly has, with that assembly.</param>
    /// <param name="types">The definitions of every type.</param>
    /// <param name="diagnostics">Receives the diagnostics.</param>
    private static void ReportShared(
        List<(TypeDefinitions Type, IAssemblySymbol Assembly)> shared,
        List<TypeDefinitions> types,
        ImmutableArray<DiagnosticInfo>.Builder diagnostics)
    {
        foreach (var group in shared.GroupBy(static s => (Product: s.Type.Product.Identity, Test: s.Assembly.Identity)))
        {
            var total = types.Count(type => type.Product.Identity.Equals(group.Key.Product));
            var count = group.Count();
            diagnostics.Add(new DiagnosticInfo(
                GeneratorDiagnostics.SharedClasses.Id,
                group.First().Type.OptInLocation,
                group.Key.Test.Name,
                count == total ? "every type" : FormattableString.Invariant($"{count} of the {total} types"),
                group.Key.Product.Name));
        }
    }

    /// <summary>Returns whether the full name of a generated class is taken: a type the compilation sees has it, or a
    /// namespace of the compilation or of a reference does, or a type the compilation sees has the full name of one of the
    /// class's enclosing namespaces (a type and a namespace cannot share a full name).</summary>
    /// <param name="compilation">The compilation of the test project.</param>
    /// <param name="fullName">The class's full name, its namespace in plain identifiers.</param>
    /// <returns><see langword="true"/> when the name is taken.</returns>
    internal static bool IsTaken(Compilation compilation, string fullName)
    {
        if (HasVisibleType(compilation, fullName))
            return true;

        for (var dot = fullName.IndexOf('.'); dot >= 0; dot = fullName.IndexOf('.', dot + 1))
        {
            if (HasVisibleType(compilation, fullName.Substring(0, dot)))
                return true;
        }

        INamespaceSymbol? current = compilation.GlobalNamespace;
        foreach (var part in fullName.Split('.'))
        {
            current = current.GetMembers(part).OfType<INamespaceSymbol>().FirstOrDefault();
            if (current is null)
                return false;
        }

        return true;
    }

    /// <summary>Returns whether the compilation sees a type with the given full name: one of its own, or an accessible
    /// one of a reference.</summary>
    /// <param name="compilation">The compilation of the test project.</param>
    /// <param name="fullName">The full name, its namespace in plain identifiers.</param>
    /// <returns><see langword="true"/> when such a type exists.</returns>
    private static bool HasVisibleType(Compilation compilation, string fullName)
        => GeneratedClass.Visible(compilation, fullName).Length > 0;

    /// <summary>Collects the definitions of the types in a namespace and its nested namespaces.</summary>
    /// <param name="ns">The namespace.</param>
    /// <param name="scan">The scan of the namespace's assembly.</param>
    /// <param name="cancellationToken">Cancels the scan.</param>
    private static void CollectNamespace(INamespaceSymbol ns, AssemblyScan scan, CancellationToken cancellationToken)
    {
        cancellationToken.ThrowIfCancellationRequested();
        foreach (var type in ns.GetTypeMembers().Where(t => scan.Sees(t)))
        {
            CollectType(type, scan);
        }

        foreach (var nested in ns.GetNamespaceMembers())
        {
            CollectNamespace(nested, scan, cancellationToken);
        }
    }

    /// <summary>Collects the definitions of a type and its nested types.</summary>
    /// <param name="type">The type.</param>
    /// <param name="scan">The scan of the type's assembly.</param>
    private static void CollectType(INamedTypeSymbol type, AssemblyScan scan)
    {
        var methods = new List<MethodDefinition>();
        // Only ordinary methods: the attribute may also sit on an accessor or an operator, which both Microsoft
        // generators ignore (they read method declarations), so such a member logs nothing.
        foreach (var method in type.GetMembers().OfType<IMethodSymbol>().Where(m => m.MethodKind is MethodKind.Ordinary && scan.Sees(m)))
        {
            if (LoggerMessageReader.AttributeOf(method) is { } attribute)
                methods.Add(Read(method, attribute, scan.Product));
        }

        if (methods.Count > 0)
            AddType(type, methods, scan);

        foreach (var nested in type.GetTypeMembers().Where(t => scan.Sees(t)))
        {
            CollectType(nested, scan);
        }
    }

    /// <summary>Adds the definitions of one type, leaving out methods that share a name (LOGA002) and a method named like
    /// the generated class (LOGA004), and the <c>All</c> list when a method is named <c>All</c> (reported as LOGA005 when the
    /// class is written). The type is added even when no method is left, so the assembly does not count as one without
    /// visible methods.</summary>
    /// <param name="type">The type.</param>
    /// <param name="methods">Its definitions.</param>
    /// <param name="scan">The scan of the type's assembly.</param>
    private static void AddType(INamedTypeSymbol type, List<MethodDefinition> methods, AssemblyScan scan)
    {
        var display = type.ToDisplayString();
        var className = GeneratedNames.ClassName(type);
        var (unique, leftOut) = UniqueMethods(methods, display, className, scan);

        string? ns = null;
        string? plainNamespace = null;
        if (type.ContainingNamespace is { IsGlobalNamespace: false } containing)
        {
            ns = containing.ToDisplayString(NamespaceFormat);
            plainNamespace = GeneratedNames.PlainName(containing);
        }

        var listsAll = !unique.Any(static method => string.Equals(method.MethodName, AllListName, StringComparison.Ordinal));
        scan.Found.Add(new TypeDefinitions(
            type.ContainingAssembly, ns, plainNamespace, className, display, unique, leftOut, scan.Location, !scan.Product.Telemetry, listsAll));
    }

    /// <summary>Splits the methods of a type into those that get a definition, ordered by name, and those that do not: two
    /// methods that share a name (LOGA002), and a method named like the generated class (LOGA004).</summary>
    /// <param name="methods">The definitions of the type's methods.</param>
    /// <param name="display">The type, as C# displays it.</param>
    /// <param name="className">The generated class name.</param>
    /// <param name="scan">The scan of the type's assembly, which receives the diagnostics.</param>
    /// <returns>The definitions to generate, and the ones left out.</returns>
    private static (ImmutableArray<MethodDefinition> Unique, ImmutableArray<MethodDefinition> LeftOut) UniqueMethods(
        List<MethodDefinition> methods, string display, string className, AssemblyScan scan)
    {
        var unique = ImmutableArray.CreateBuilder<MethodDefinition>();
        var leftOut = ImmutableArray.CreateBuilder<MethodDefinition>();
        foreach (var group in methods
            .GroupBy(static m => m.MethodName, StringComparer.Ordinal)
            .OrderBy(static g => g.Key, StringComparer.Ordinal))
        {
            if (group.Skip(1).Any())
            {
                scan.Diagnostics.Add(new DiagnosticInfo(GeneratorDiagnostics.DuplicateMethodName.Id, scan.Location, display, group.Key));
                leftOut.AddRange(group);
            }
            else if (string.Equals(group.Key, className, StringComparison.Ordinal))
            {
                scan.Diagnostics.Add(new DiagnosticInfo(GeneratorDiagnostics.NameTaken.Id, scan.Location, className, display + "." + group.Key));
                leftOut.AddRange(group);
            }
            else
            {
                unique.Add(group.First());
            }
        }

        return (unique.ToImmutable(), leftOut.ToImmutable());
    }

    /// <summary>Reads the definition of a method from its <c>[LoggerMessage]</c> attribute, constructor arguments and
    /// named arguments alike.</summary>
    /// <param name="method">The method.</param>
    /// <param name="attribute">Its attribute.</param>
    /// <param name="product">How the product's logging generator writes records.</param>
    /// <returns>The definition.</returns>
    private static MethodDefinition Read(IMethodSymbol method, AttributeData attribute, ProductLogging product)
    {
        var (eventId, eventName, level, message) = LoggerMessageReader.Arguments(attribute);

        // Both Microsoft generators name the event after the method when the event name is empty or whitespace. An empty
        // or absent message is no template (one logs an empty one, the other none; a definition treats both alike).
        var nameSet = !string.IsNullOrWhiteSpace(eventName);
        var name = nameSet ? eventName! : method.Name;
        var template = string.IsNullOrEmpty(message) ? null : message;
        return new MethodDefinition(
            method.Name,
            eventId ?? product.EventId(name, nameSet, method.Name),
            nameSet ? LoggedTemplate.EventName(name) : name,
            level,
            template is null ? null : LoggedTemplate.Of(template, product),
            MethodPlaceholders.Of(method, template, level is not null, product),
            method.Parameters.Any(static parameter => ParameterRoles.CanBeException(parameter.Type)));
    }
}
