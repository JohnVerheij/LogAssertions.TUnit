using Microsoft.CodeAnalysis;

namespace LogAssertions.Generator;

/// <summary>The diagnostics the generator and the analyzers report. Their IDs are listed in AnalyzerReleases.Shipped.md and
/// AnalyzerReleases.Unshipped.md.</summary>
internal static class GeneratorDiagnostics
{
    /// <summary>The ID of <see cref="TextMatch"/>, which its code fix names.</summary>
    internal const string TextMatchId = "LOGA007";

    /// <summary>The ID of <see cref="ManyMethods"/>.</summary>
    internal const string ManyMethodsId = "LOGA008";

    /// <summary>The category of every diagnostic.</summary>
    private const string Category = "LogAssertions";

    /// <summary>An opted-in assembly has no <c>[LoggerMessage]</c> method the test project can see.</summary>
    internal static readonly DiagnosticDescriptor NoVisibleMethods = new(
        id: "LOGA001",
        title: "No [LoggerMessage] method is visible",
        messageFormat: "No [LoggerMessage] method of assembly '{0}' is visible to this project, so no log definitions are generated for it: make the methods internal and name this project in InternalsVisibleTo, or match the records of a private one with WithEventId",
        category: Category,
        defaultSeverity: DiagnosticSeverity.Warning,
        isEnabledByDefault: true,
        description: "A test project compiles against the reference assembly of the product, which has no private members. Make the log methods internal and name this project in the product assembly's InternalsVisibleTo. The records of a method that stays private carry its event ID and its name, so WithEventId and WithEventName match them without a definition.");

    /// <summary>A type has two <c>[LoggerMessage]</c> methods with the same name.</summary>
    internal static readonly DiagnosticDescriptor DuplicateMethodName = new(
        id: "LOGA002",
        title: "Two [LoggerMessage] methods share a name",
        messageFormat: "Type '{0}' has more than one [LoggerMessage] method named '{1}', so no log definition is generated for them",
        category: Category,
        defaultSeverity: DiagnosticSeverity.Warning,
        isEnabledByDefault: true,
        description: "A generated definition is named after its method. Give each [LoggerMessage] method of a type its own name.");

    /// <summary>A generated name is already taken: a type the compilation sees or a namespace has the generated class's
    /// full name, a type has the full name of one of its enclosing namespaces, or a method has the class's name.</summary>
    internal static readonly DiagnosticDescriptor NameTaken = new(
        id: "LOGA004",
        title: "A generated name is taken",
        messageFormat: "The generated name '{0}' is already taken, so no log definitions are generated for '{1}'",
        category: Category,
        defaultSeverity: DiagnosticSeverity.Warning,
        isEnabledByDefault: true,
        description: "A generated class is named after its type with LogDefinitions appended, and its fields after the methods. A type or namespace that already has the class's full name, a type named like one of the namespaces the class is declared in, or a method named like the class, would not compile.");

    /// <summary>A <c>[LoggerMessage]</c> method is named like the <c>All</c> list of its generated class.</summary>
    internal static readonly DiagnosticDescriptor AllListTaken = new(
        id: "LOGA005",
        title: "A [LoggerMessage] method is named All",
        messageFormat: "Type '{0}' has a [LoggerMessage] method named 'All', so its generated class '{1}' has no All list",
        category: Category,
        defaultSeverity: DiagnosticSeverity.Info,
        isEnabledByDefault: true,
        description: "A generated class lists its definitions in a field named All. A [LoggerMessage] method named All takes that name for its own definition, so the class gets no list. Rename the method to get it.");

    /// <summary>Two types would generate the same class.</summary>
    internal static readonly DiagnosticDescriptor DuplicateClassName = new(
        id: "LOGA003",
        title: "Two types would generate the same class",
        messageFormat: "Types '{0}' and '{1}' would both generate class '{2}', so no log definitions are generated for them",
        category: Category,
        defaultSeverity: DiagnosticSeverity.Warning,
        isEnabledByDefault: true,
        description: "Two opted-in assemblies have a type of the same name in the same namespace, or two names join to the same generated class name.");

    /// <summary>A referenced test assembly already has the generated classes of an opted-in product assembly.</summary>
    internal static readonly DiagnosticDescriptor SharedClasses = new(
        id: "LOGA006",
        title: "A referenced assembly already has the log definitions",
        messageFormat: "Assembly '{0}' already generates the log definitions of {1} of assembly '{2}', so this project uses those and generates none of its own for them",
        category: Category,
        defaultSeverity: DiagnosticSeverity.Info,
        isEnabledByDefault: true,
        description: "A test-utilities assembly that opts in the same product assembly, and names this project in its InternalsVisibleTo, shares the classes the generator wrote for it. Use them as if they were generated here. Keep the GenerateLogDefinitions attribute in this project, also when they are there for every type: with it, each build checks the class of every product type whose log methods this project sees, and reports LOGA004 for one that no longer matches. A class whose type is gone, or has no such method any more, is not checked.");

    /// <summary>A text check that needs a match, on a text in the template of one or two <c>[LoggerMessage]</c>
    /// methods.</summary>
    internal static readonly DiagnosticDescriptor TextMatch = new(
        id: TextMatchId,
        title: "A text check that a log definition covers",
        messageFormat: "The check fits {0}: match the definition with {1}",
        category: Category,
        defaultSeverity: DiagnosticSeverity.Info,
        isEnabledByDefault: true,
        description: "A text check fails when the line is reworded, and passes on any other line with the text. Matching the definition takes the records of that [LoggerMessage] method, whatever their text. The rule is silent on HasNotLogged and on counts that admit zero, on a check that three or more log methods fit (LOGA008), on one code name such as GetOrderStatus, which a line often has from a value, and on a text no visible template has in one piece.",
        helpLinkUri: "https://logassertions.dev/#loga007");

    /// <summary>A text check that needs a match, and that three or more <c>[LoggerMessage]</c> methods
    /// fit.</summary>
    internal static readonly DiagnosticDescriptor ManyMethods = new(
        id: ManyMethodsId,
        title: "A text check that several log methods fit",
        messageFormat: "The check fits {0} log methods, among them {1}: name the one the test means with Matching, or the ones with MatchingAny{2}",
        category: Category,
        defaultSeverity: DiagnosticSeverity.Info,
        isEnabledByDefault: true,
        description: "With a text that several log methods have in their message template, the check also passes when the line the test is about is not logged but another one with the text is. The level, the other texts, the property keys and the exception of the check are counted in. Matching the definition says which line the test means.",
        helpLinkUri: "https://logassertions.dev/#loga008");
}
