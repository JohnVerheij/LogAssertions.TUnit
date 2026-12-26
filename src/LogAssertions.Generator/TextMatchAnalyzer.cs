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
/// Reports a text check, <c>Containing</c>, <c>ContainingAll</c> or <c>ContainingAny</c> with constant texts, that needs a
/// matching record (<c>HasLogged()</c>, <c>WillLog()</c>, a step of <c>HasLoggedSequence()</c>) and whose text lies in the
/// static text of the <c>[LoggerMessage]</c> templates the project sees. <c>LOGA007</c> (info), when one or two log methods
/// fit the whole check: matching the definition instead says which line the test means, and keeps passing when the line is
/// reworded. <c>LOGA008</c> (info), when more do and each filter of the check is read: the check does not say which line the
/// test means.
/// </summary>
/// <remarks>
/// <para>Silent on a check that can pass without a match (<c>HasNotLogged()</c>, <c>Never()</c>, <c>AtMost(n)</c>): the text
/// also excludes the line from a source without a definition. Silent on a text that no template has in one piece, that is
/// one code name (often a value's text), or that is not a constant; on a check that matches by identity already; and where
/// the chain is not in view as a whole (see <see cref="LogChain"/>). A check gets one report, on the text check that the
/// fewest templates explain.</para>
/// <para>A log method fits when its template has the text, and no other call of the check leaves out its records (see
/// <see cref="RecordFilter"/>). Another text of the check, also one of a <c>ContainingAll</c>, leaves only the methods that
/// have both, when a method has it; a text that no method has is in a value. Silent when each text is in a method and none
/// has them all: one of them is in a value then, and the check does not say which. Silent too when the methods that are left
/// have a text of a <c>ContainingAny</c> but not each of them: the other text is there for another record.</para>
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

    /// <summary>The most methods whose definitions are named: with more, the check does not say which one it means.</summary>
    private const int MaxDefinitions = 2;

    /// <summary>The number of methods the message of <c>LOGA008</c> names.</summary>
    private const int Examples = 3;

    /// <inheritdoc/>
    public override ImmutableArray<DiagnosticDescriptor> SupportedDiagnostics { get; } = [GeneratorDiagnostics.TextMatch, GeneratorDiagnostics.ManyMethods];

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

    /// <summary>Reports an invocation when it is a text check that log methods explain, and the one of its check that the
    /// fewest explain (the first on a tie).</summary>
    /// <param name="context">The context of the invocation.</param>
    /// <param name="templates">The visible templates.</param>
    private static void Analyze(OperationAnalysisContext context, Lazy<ImmutableArray<TemplateDefinition>> templates)
    {
        if (context.Operation is not IInvocationOperation call || TextCheck.Read(call) is null)
            return;

        var calls = LogChain.CheckOf(call);
        var checks = calls.Select(TextCheck.Read).OfType<TextCheck>().ToList();
        var explained = Explained(checks, calls, templates.Value, context.CancellationToken);
        if (explained.Count is 0 || explained[0].Check.Call != call)
            return;

        var reported = explained[0].Check;
        var parts = Explained(checks.SelectMany(static check => check.Parts()), calls, templates.Value, context.CancellationToken);
        var methods = Fitting([.. explained, .. parts], checks, calls, context.CancellationToken);
        if (methods.Count > MaxDefinitions)
            ReportMany(context, reported, calls, methods);
        else if (HaveDefinitions(methods))
            Report(context, reported, methods, checks.Where(check => check != reported && methods.TrueForAll(check.IsPassedBy)));
    }

    /// <summary>Returns the methods that fit all texts that log methods explain.</summary>
    /// <param name="explained">The text checks that log methods explain, each with its methods; at least one.</param>
    /// <param name="checks">All text checks of the check they are in.</param>
    /// <param name="calls">All calls of that check.</param>
    /// <param name="cancellationToken">A token to cancel the reads.</param>
    /// <returns>The methods, or none when they leave a text of a <c>ContainingAny</c> to another record, or when another call
    /// cannot stay next to their definitions.</returns>
    private static List<TemplateDefinition> Fitting(
        List<(TextCheck Check, List<TemplateDefinition> Methods)> explained,
        List<TextCheck> checks,
        IReadOnlyList<IInvocationOperation> calls,
        CancellationToken cancellationToken)
    {
        var methods = explained.Aggregate(explained[0].Methods, static (methods, other) => methods.FindAll(other.Check.IsPassedBy));
        return !checks.Exists(check => check.IsPartlyCoveredBy(methods))
            && calls.All(call => RecordFilter.GoesWithDefinitions(call, methods, cancellationToken))
                ? methods
                : [];
    }

    /// <summary>Returns whether a test can match methods by their definitions: there is one at least, and each has a
    /// definition that goes with those of the others.</summary>
    /// <param name="methods">The methods.</param>
    /// <returns><see langword="true"/> when it can.</returns>
    private static bool HaveDefinitions(List<TemplateDefinition> methods)
        => methods.Count > 0 && methods.TrueForAll(method => IsAChoice(method, methods));

    /// <summary>Returns whether a method has a definition that goes with those of the others. A method without one takes no
    /// choice away.</summary>
    /// <param name="method">The method.</param>
    /// <param name="methods">All the methods.</param>
    /// <returns><see langword="true"/> when it has.</returns>
    private static bool IsAChoice(TemplateDefinition method, List<TemplateDefinition> methods)
        => method.Usable && methods.TrueForAll(other => !other.Usable || method.GoesWith(other));

    /// <summary>Returns the text checks that log methods explain, each with those methods, the one with the fewest
    /// first.</summary>
    /// <param name="checks">The text checks of a check.</param>
    /// <param name="calls">All calls of that check, each of which can leave out methods.</param>
    /// <param name="templates">The visible templates.</param>
    /// <param name="cancellationToken">A token to cancel the reads.</param>
    /// <returns>The text checks.</returns>
    private static List<(TextCheck Check, List<TemplateDefinition> Methods)> Explained(
        IEnumerable<TextCheck> checks, IReadOnlyList<IInvocationOperation> calls, ImmutableArray<TemplateDefinition> templates, CancellationToken cancellationToken)
        => [.. checks
            .Select(check => (Check: check, Methods: check.Explains(templates).Where(template => calls.All(call => RecordFilter.Admits(call, template, cancellationToken))).ToList()))
            .Where(static candidate => candidate.Methods.Count > 0)
            .OrderBy(static candidate => candidate.Methods.Count)];

    /// <summary>Reports a text check that more methods fit than the test can mean by it. Not when the rule does not know what
    /// one of the other calls leaves out, as that call can say which line it is, and not when too few of the methods have a
    /// definition to choose from, one that goes with those of the others.</summary>
    /// <param name="context">The context of the invocation.</param>
    /// <param name="check">The text check.</param>
    /// <param name="calls">All calls of its check.</param>
    /// <param name="methods">The methods.</param>
    private static void ReportMany(
        OperationAnalysisContext context, TextCheck check, IReadOnlyList<IInvocationOperation> calls, List<TemplateDefinition> methods)
    {
        var named = methods.FindAll(method => IsAChoice(method, methods));
        if (named.Count <= MaxDefinitions || !calls.All(call => RecordFilter.Reads(call, methods, context.CancellationToken)))
            return;

        context.ReportDiagnostic(Diagnostic.Create(
            GeneratorDiagnostics.ManyMethods,
            check.Location,
            methods.Count,
            string.Join(", ", named.Take(Examples).Select(static method => method.Display)),
            OptIn(named)));
    }

    /// <summary>Reports a text check that one or two definitions cover.</summary>
    /// <param name="context">The context of the invocation.</param>
    /// <param name="check">The text check.</param>
    /// <param name="definitions">The definitions that explain it.</param>
    /// <param name="redundant">The other text checks of the same check that every record of the definitions passes.</param>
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

    /// <summary>Returns the replacement the message names: the call, the missing opt-in when a product assembly has none,
    /// and for two definitions the choice between them, which only the author of the test can make.</summary>
    /// <param name="definitions">The definitions.</param>
    /// <returns>The advice.</returns>
    private static string Advice(List<TemplateDefinition> definitions)
    {
        var call = (definitions.Count > 1 ? "MatchingAny(" : "Matching(") + string.Join(", ", definitions.Select(static definition => definition.FieldDisplay)) + ")";
        return call + OptIn(definitions) + (definitions.Count > 1 ? "; use Matching when the test means only one of them" : string.Empty);
    }

    /// <summary>Returns the opt-in that a message asks for: the attribute for each product assembly without generated
    /// classes.</summary>
    /// <param name="definitions">The definitions the message is about.</param>
    /// <returns>The clause, or an empty string when each definition is there.</returns>
    private static string OptIn(List<TemplateDefinition> definitions)
    {
        var missing = definitions
            .Where(static definition => definition.GeneratedClass is null)
            .Select(static definition => "'" + definition.ProductName + "'")
            .Distinct(StringComparer.Ordinal)
            .ToList();
        return missing.Count is 0 ? string.Empty : ", after a GenerateLogDefinitions attribute for assembly " + string.Join(" and ", missing);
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
