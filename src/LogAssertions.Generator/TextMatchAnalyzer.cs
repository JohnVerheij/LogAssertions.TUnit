using System;
using System.Collections.Generic;
using System.Collections.Immutable;
using System.Linq;
using System.Threading;
using Microsoft.CodeAnalysis;
using Microsoft.CodeAnalysis.Diagnostics;
using Microsoft.CodeAnalysis.Operations;

namespace LogAssertions.Generator;

/// <summary>
/// Reports <c>LOGA007</c> (info) for a text check, <c>Containing</c>, <c>ContainingAll</c> or <c>ContainingAny</c> with
/// constant texts, that needs a matching record (<c>HasLogged()</c>, <c>WillLog()</c>, a step of
/// <c>HasLoggedSequence()</c>) and whose text lies in the static text of one or two <c>[LoggerMessage]</c> templates the
/// project sees: matching the definition instead says which line the test means, and keeps passing when the line is
/// reworded.
/// </summary>
/// <remarks>
/// <para>Silent on a check that can pass without a match (<c>HasNotLogged()</c>, <c>Never()</c>, <c>AtMost(n)</c>): the text
/// also excludes the line from a source without a definition. Silent on a text that three or more templates share, that no
/// template has in one piece, that is one code name (often a value's text), or that is not a constant; on a check that
/// matches by identity already; and where the chain is not in view as a whole (see <see cref="LogChain"/>). A check gets
/// one report, on the text check that the fewest templates explain.</para>
/// <para>The properties of the diagnostic name the generated classes and definitions the code fix writes; without them
/// there is no fix. The additional locations are the other text checks of the same check that the definitions make
/// redundant.</para>
/// </remarks>
[DiagnosticAnalyzer(LanguageNames.CSharp)]
public sealed class TextMatchAnalyzer : DiagnosticAnalyzer
{
    /// <summary>The property that names the generated definitions, each as the metadata name of its class, a dot, and the
    /// name of its field, separated by <see cref="DefinitionSeparator"/>.</summary>
    internal const string DefinitionsProperty = "Definitions";

    /// <summary>The separator of the definitions, which no name has.</summary>
    internal const char DefinitionSeparator = ';';

    /// <summary>The most templates that can explain a text: a text more of them share is a text check on purpose.</summary>
    private const int MaxDefinitions = 2;

    /// <inheritdoc/>
    public override ImmutableArray<DiagnosticDescriptor> SupportedDiagnostics { get; } = [GeneratorDiagnostics.TextMatch];

    /// <inheritdoc/>
    public override void Initialize(AnalysisContext context)
    {
        if (context is null)
            throw new ArgumentNullException(nameof(context));

        context.ConfigureGeneratedCodeAnalysis(GeneratedCodeAnalysisFlags.None);
        context.EnableConcurrentExecution();
        context.RegisterCompilationStartAction(static start =>
        {
            // Read once, and only when the project has a text check that qualifies. Not with the token of the action that
            // comes first: a lazy value would keep its cancellation for all the others.
            var templates = new Lazy<ImmutableArray<TemplateDefinition>>(() => VisibleTemplates.Of(start.Compilation, CancellationToken.None));
            start.RegisterOperationAction(operation => Analyze(operation, templates), OperationKind.Invocation);
        });
    }

    /// <summary>Reports an invocation when it is a text check that definitions explain, and the one of its check that the
    /// fewest explain (the first on a tie).</summary>
    /// <param name="context">The context of the invocation.</param>
    /// <param name="templates">The visible templates.</param>
    private static void Analyze(OperationAnalysisContext context, Lazy<ImmutableArray<TemplateDefinition>> templates)
    {
        if (context.Operation is not IInvocationOperation call || TextCheck.Read(call) is null)
            return;

        var calls = LogChain.CheckOf(call);
        var checks = calls.Select(TextCheck.Read).OfType<TextCheck>().ToList();
        var (reported, definitions) = checks
            .Select(check => (Check: check, Definitions: Definitions(check, calls, templates.Value)))
            .Where(static candidate => candidate.Definitions.Count > 0)
            .OrderBy(static candidate => candidate.Definitions.Count)
            .FirstOrDefault();
        if (reported?.Call == call)
            Report(context, reported, definitions, checks.Where(check => check != reported && definitions.TrueForAll(check.IsSurelyPassedBy)));
    }

    /// <summary>Returns the definitions that explain a text check.</summary>
    /// <param name="check">The text check.</param>
    /// <param name="calls">The calls of the check it is part of.</param>
    /// <param name="templates">The visible templates.</param>
    /// <returns>One or two definitions, or none when the text check is not reported.</returns>
    private static List<TemplateDefinition> Definitions(
        TextCheck check, IReadOnlyList<IInvocationOperation> calls, ImmutableArray<TemplateDefinition> templates)
    {
        var explained = check.Explains(templates);
        if (explained.Count > MaxDefinitions)
            return [];

        // A method whose level or text the chain excludes logged none of the records the chain takes.
        var definitions = explained
            .Where(template => calls.All(call => LevelFilter.Admits(call, template.Level) && !TextCheck.Excludes(call, template)))
            .ToList();
        return definitions.TrueForAll(definition => definition.Usable && definitions.TrueForAll(definition.GoesWith)) ? definitions : [];
    }

    /// <summary>Reports a text check.</summary>
    /// <param name="context">The context of the invocation.</param>
    /// <param name="check">The text check.</param>
    /// <param name="definitions">The definitions that explain it.</param>
    /// <param name="redundant">The other text checks of the same check that every record of the definitions passes, whatever
    /// the culture of the test run.</param>
    private static void Report(
        OperationAnalysisContext context, TextCheck check, List<TemplateDefinition> definitions, IEnumerable<TextCheck> redundant)
    {
        context.ReportDiagnostic(Diagnostic.Create(
            GeneratorDiagnostics.TextMatch,
            check.Location,
            redundant.Select(static other => other.Location),
            Properties(definitions),
            string.Join(" and ", definitions.Select(static definition => definition.Display)),
            Advice(definitions)));
    }

    /// <summary>Returns the replacement the message names: the call, and the missing opt-in when a product assembly has
    /// none.</summary>
    /// <param name="definitions">The definitions.</param>
    /// <returns>The advice.</returns>
    private static string Advice(List<TemplateDefinition> definitions)
    {
        var call = (definitions.Count > 1 ? "MatchingAny(" : "Matching(") + string.Join(", ", definitions.Select(static definition => definition.FieldDisplay)) + ")";
        var missing = definitions
            .Where(static definition => definition.GeneratedClass is null)
            .Select(static definition => "'" + definition.ProductName + "'")
            .Distinct(StringComparer.Ordinal)
            .ToList();
        return missing.Count is 0 ? call : call + ", after a GenerateLogDefinitions attribute for assembly " + string.Join(" and ", missing);
    }

    /// <summary>Returns the property that names the generated definitions for the code fix.</summary>
    /// <param name="definitions">The definitions.</param>
    /// <returns>The property; none when a class is not generated yet.</returns>
    private static ImmutableDictionary<string, string?> Properties(List<TemplateDefinition> definitions)
        => definitions.Exists(static definition => definition.GeneratedClass is null)
            ? ImmutableDictionary<string, string?>.Empty
            : ImmutableDictionary<string, string?>.Empty.Add(
                DefinitionsProperty,
                string.Join(DefinitionSeparator.ToString(), definitions.Select(static definition => definition.MetadataName)));
}
