using System;
using System.Collections.Generic;
using System.Collections.Immutable;
using System.Globalization;
using System.IO;
using System.Linq;
using System.Text;
using System.Threading;
using System.Threading.Tasks;
using LogAssertions.CodeFixes;
using LogAssertions.Generator;
using Microsoft.CodeAnalysis;
using Microsoft.CodeAnalysis.CodeActions;
using Microsoft.CodeAnalysis.CodeFixes;
using Microsoft.CodeAnalysis.CSharp;
using Microsoft.CodeAnalysis.Diagnostics;
using Microsoft.CodeAnalysis.Text;

namespace LogAssertions.TUnit.Tests.Analyzers;

/// <summary>
/// Runs <see cref="TextMatchAnalyzer"/> on C# snippets as a build does: a product assembly with log methods is compiled to
/// metadata, <see cref="LogDefinitionGenerator"/> runs on the snippet that references it, and the analyzer reads the
/// result; <see cref="TextMatchCodeFixProvider"/> runs in a workspace. A snippet marks each expected diagnostic as
/// <c>{|LOGA007:code|}</c>. A snippet, and the text a fix gives, must compile without errors, so a test cannot pass on code
/// a consumer could not write.
/// </summary>
internal static class AnalyzerHarness
{
    /// <summary>The using directives every snippet starts with; the namespace of the product is not among them.</summary>
    internal const string Usings = """
        using System;
        using System.Threading.Tasks;
        using LogAssertions;
        using LogAssertions.TUnit;
        using Microsoft.Extensions.Logging;
        using Microsoft.Extensions.Logging.Testing;
        using TUnit.Assertions;
        using TUnit.Assertions.Extensions;

        """;

    /// <summary>The name of the snippets' assembly; a product names it in <c>InternalsVisibleTo</c>.</summary>
    private const string ConsumerName = "Snippet";

    /// <summary>The metadata of the assemblies the test runs with, the test assembly itself left out.</summary>
    private static readonly Lazy<MetadataReference[]> Platform = new(static () =>
        [.. ((string)AppContext.GetData("TRUSTED_PLATFORM_ASSEMBLIES")!)
            .Split(Path.PathSeparator)
            .Where(static path => !string.Equals(Path.GetFileName(path), "LogAssertions.TUnit.Tests.dll", StringComparison.OrdinalIgnoreCase))
            .Select(static path => MetadataReference.CreateFromFile(path))]);

    /// <summary>The options every snippet is parsed with.</summary>
    private static readonly CSharpParseOptions ParseOptions = new(LanguageVersion.Latest);

    /// <summary>Compiles an assembly and returns it as metadata, the way a test project sees it.</summary>
    /// <param name="assemblyName">The assembly name.</param>
    /// <param name="source">The source.</param>
    /// <param name="references">Further references.</param>
    /// <returns>The metadata reference.</returns>
    internal static MetadataReference Assembly(string assemblyName, string source, params MetadataReference[] references)
    {
        var compilation = CSharpCompilation.Create(
            assemblyName,
            [CSharpSyntaxTree.ParseText(source, ParseOptions)],
            [.. Platform.Value, .. references],
            new CSharpCompilationOptions(OutputKind.DynamicallyLinkedLibrary));
        CSharpGeneratorDriver.Create(new LogDefinitionGenerator()).RunGeneratorsAndUpdateCompilation(compilation, out var output, out _);
        using var image = new MemoryStream();
        var emit = output.Emit(image);
        return emit.Success
            ? MetadataReference.CreateFromImage(image.ToArray())
            : throw new InvalidOperationException("The assembly did not compile: " + string.Join("; ", Errors(emit.Diagnostics)));
    }

    /// <summary>Checks that the analyzer reports exactly the marked diagnostics of a snippet.</summary>
    /// <param name="markup">The marked source, without the using directives.</param>
    /// <param name="products">The assemblies the snippet references besides the platform's.</param>
    /// <param name="cancellationToken">The test's token.</param>
    /// <returns>The diagnostics, in source order, for checks of the message.</returns>
    internal static async Task<ImmutableArray<Diagnostic>> VerifyAsync(string markup, MetadataReference[] products, CancellationToken cancellationToken)
    {
        var (text, expected) = ParseMarkup(Usings + markup);
        using var workspace = new AdhocWorkspace();
        var diagnostics = await DiagnosticsAsync(AddSnippet(workspace, text, products), cancellationToken);
        var actual = diagnostics.Select(static d => (d.Id, d.Location.SourceSpan)).ToList();
        if (!actual.SequenceEqual(expected))
        {
            var source = SourceText.From(text);
            throw new InvalidOperationException(
                "The diagnostics differ.\nExpected:\n" + string.Join('\n', expected.Select(e => e.Id + " " + source.ToString(e.Span)))
                + "\nActual:\n" + string.Join('\n', diagnostics.Select(d => d.Id + " " + source.ToString(d.Location.SourceSpan) + ": " + d.GetMessage(CultureInfo.InvariantCulture))));
        }

        return diagnostics;
    }

    /// <summary>Checks the code fix on a marked snippet: the analyzer reports exactly the marked diagnostics; fixing the
    /// first one again and again until none is left gives <paramref name="fixedMarkup"/>, and so does one fix-all over the
    /// document; and the fixed source compiles, with no diagnostic left.</summary>
    /// <param name="markup">The marked source, without the using directives.</param>
    /// <param name="fixedMarkup">The exact text expected after the fix, with its using directives.</param>
    /// <param name="products">The assemblies the snippet references besides the platform's.</param>
    /// <param name="cancellationToken">The test's token.</param>
    /// <returns>A task that completes when the check passed.</returns>
    internal static async Task VerifyFixAsync(string markup, string fixedMarkup, MetadataReference[] products, CancellationToken cancellationToken)
    {
        await VerifyAsync(markup, products, cancellationToken);
        var (text, _) = ParseMarkup(Usings + markup);

        using var workspace = new AdhocWorkspace();
        var document = AddSnippet(workspace, text, products);
        Compare("Fixed all at once", fixedMarkup, await TextAsync(await FixAllAsync(document, cancellationToken), cancellationToken));

        for (var diagnostics = await DiagnosticsAsync(document, cancellationToken); diagnostics.Length > 0;)
        {
            var actions = await ActionsAsync(document, diagnostics[0], cancellationToken);
            document = await ApplyAsync(actions.Single(), document, cancellationToken);
            var left = await DiagnosticsAsync(document, cancellationToken);
            diagnostics = left.Length < diagnostics.Length ? left : throw new InvalidOperationException("The fix left as many diagnostics as it found.");
        }

        Compare("Fixed one at a time", fixedMarkup, await TextAsync(document, cancellationToken));
    }

    /// <summary>Checks that the analyzer reports exactly the marked diagnostics of a snippet and the code fix offers nothing
    /// for them.</summary>
    /// <param name="markup">The marked source, without the using directives.</param>
    /// <param name="products">The assemblies the snippet references besides the platform's.</param>
    /// <param name="cancellationToken">The test's token.</param>
    /// <returns>The diagnostics, in source order.</returns>
    internal static async Task<ImmutableArray<Diagnostic>> VerifyNoFixAsync(string markup, MetadataReference[] products, CancellationToken cancellationToken)
    {
        await VerifyAsync(markup, products, cancellationToken);
        var (text, _) = ParseMarkup(Usings + markup);
        using var workspace = new AdhocWorkspace();
        var document = AddSnippet(workspace, text, products);
        var diagnostics = await DiagnosticsAsync(document, cancellationToken);
        foreach (var diagnostic in diagnostics)
        {
            var actions = await ActionsAsync(document, diagnostic, cancellationToken);
            if (actions.Count > 0)
                throw new InvalidOperationException("A fix was offered for " + diagnostic);
        }

        Compare("A fix-all changes nothing", text, await TextAsync(await FixAllAsync(document, cancellationToken), cancellationToken));
        return diagnostics;
    }

    /// <summary>Returns the actions the code fix offers for a diagnostic.</summary>
    /// <param name="document">The document.</param>
    /// <param name="diagnostic">The diagnostic.</param>
    /// <param name="cancellationToken">The test's token.</param>
    /// <returns>The actions.</returns>
    private static async Task<List<CodeAction>> ActionsAsync(Document document, Diagnostic diagnostic, CancellationToken cancellationToken)
    {
        var actions = new List<CodeAction>();
        await new TextMatchCodeFixProvider().RegisterCodeFixesAsync(
            new CodeFixContext(document, diagnostic, (action, _) => actions.Add(action), cancellationToken));
        return actions;
    }

    /// <summary>Fixes every diagnostic of a document with one fix-all.</summary>
    /// <param name="document">The document.</param>
    /// <param name="cancellationToken">The test's token.</param>
    /// <returns>The fixed document.</returns>
    private static async Task<Document> FixAllAsync(Document document, CancellationToken cancellationToken)
    {
        var fix = new TextMatchCodeFixProvider();
        var context = new FixAllContext(
            document,
            fix,
            FixAllScope.Document,
            "Match the log definition",
            fix.FixableDiagnosticIds,
            new KnownDiagnostics(await DiagnosticsAsync(document, cancellationToken)),
            cancellationToken);
        var action = await fix.GetFixAllProvider().GetFixAsync(context);
        return action is null ? document : await ApplyAsync(action, document, cancellationToken);
    }

    /// <summary>Applies a code action and returns the changed document.</summary>
    /// <param name="action">The code action.</param>
    /// <param name="document">The document it changes.</param>
    /// <param name="cancellationToken">The test's token.</param>
    /// <returns>The document after the change.</returns>
    private static async Task<Document> ApplyAsync(CodeAction action, Document document, CancellationToken cancellationToken)
    {
        var operations = await action.GetOperationsAsync(cancellationToken);
        return operations.OfType<ApplyChangesOperation>().SingleOrDefault()?.ChangedSolution.GetDocument(document.Id) ?? document;
    }

    /// <summary>Compiles the project of a document, runs the generator on it and the analyzer on the result.</summary>
    /// <param name="document">The document.</param>
    /// <param name="cancellationToken">The test's token.</param>
    /// <returns>The diagnostics of the analyzer, in source order.</returns>
    private static async Task<ImmutableArray<Diagnostic>> DiagnosticsAsync(Document document, CancellationToken cancellationToken)
    {
        var compilation = (await document.Project.GetCompilationAsync(cancellationToken))!;
        var errors = Errors(compilation.GetDiagnostics(cancellationToken));
        if (errors.Length > 0)
            throw new InvalidOperationException("The snippet does not compile: " + string.Join('\n', errors) + "\n" + await TextAsync(document, cancellationToken));

        var diagnostics = await compilation.WithAnalyzers([new TextMatchAnalyzer()]).GetAllDiagnosticsAsync(cancellationToken);
        return [.. diagnostics.Where(static d => d.Id is "AD0001" || d.Id.StartsWith("LOGA", StringComparison.Ordinal)).OrderBy(static d => d.Location.SourceSpan.Start)];
    }

    /// <summary>Adds a project with the snippet, and what the generator writes for it, to a workspace.</summary>
    /// <param name="workspace">The workspace.</param>
    /// <param name="text">The source of the snippet.</param>
    /// <param name="products">The assemblies it references besides the platform's.</param>
    /// <returns>The document of the snippet.</returns>
    private static Document AddSnippet(AdhocWorkspace workspace, string text, MetadataReference[] products)
    {
        var options = new CSharpCompilationOptions(OutputKind.DynamicallyLinkedLibrary, nullableContextOptions: NullableContextOptions.Enable);
        MetadataReference[] references = [.. Platform.Value, .. products];
        var compilation = CSharpCompilation.Create(ConsumerName, [CSharpSyntaxTree.ParseText(text, ParseOptions)], references, options);
        var generated = CSharpGeneratorDriver.Create(new LogDefinitionGenerator()).RunGenerators(compilation).GetRunResult().GeneratedTrees;

        var project = workspace.AddProject(ProjectInfo.Create(
            ProjectId.CreateNewId(), VersionStamp.Default, ConsumerName, ConsumerName, LanguageNames.CSharp,
            compilationOptions: options, parseOptions: ParseOptions, metadataReferences: references));
        foreach (var tree in generated)
        {
            workspace.AddDocument(project.Id, Path.GetFileName(tree.FilePath), tree.GetText());
        }

        return workspace.AddDocument(project.Id, "Test0.cs", SourceText.From(text));
    }

    /// <summary>Returns the errors among diagnostics.</summary>
    /// <param name="diagnostics">The diagnostics.</param>
    /// <returns>The errors.</returns>
    private static Diagnostic[] Errors(ImmutableArray<Diagnostic> diagnostics)
        => [.. diagnostics.Where(static d => d.Severity is DiagnosticSeverity.Error)];

    /// <summary>Returns the text of a document.</summary>
    /// <param name="document">The document.</param>
    /// <param name="cancellationToken">The test's token.</param>
    /// <returns>The text.</returns>
    private static async Task<string> TextAsync(Document document, CancellationToken cancellationToken)
        => (await document.GetTextAsync(cancellationToken)).ToString();

    /// <summary>Throws when the fixed text differs, with both texts.</summary>
    /// <param name="step">What was done.</param>
    /// <param name="expected">The expected text.</param>
    /// <param name="actual">The text the fix gave.</param>
    private static void Compare(string step, string expected, string actual)
    {
        if (!string.Equals(Normalized(expected), Normalized(actual), StringComparison.Ordinal))
            throw new InvalidOperationException(step + ": the text differs.\nExpected:\n" + expected + "\nActual:\n" + actual);
    }

    /// <summary>Returns a text with LF line ends: a workspace adds the line ends of the system.</summary>
    /// <param name="text">The text.</param>
    /// <returns>The normalized text.</returns>
    private static string Normalized(string text) => text.ReplaceLineEndings("\n");

    /// <summary>Splits a marked source into its text and the marked spans.</summary>
    /// <param name="markup">The marked source.</param>
    /// <returns>The text and the marks, in source order.</returns>
    private static (string Text, List<(string Id, TextSpan Span)> Marks) ParseMarkup(string markup)
    {
        var text = new StringBuilder();
        var marks = new List<(string Id, TextSpan Span)>();
        var rest = Normalized(markup).AsSpan();
        while (rest.IndexOf("{|") is var open and >= 0)
        {
            var colon = open + rest[open..].IndexOf(':');
            var close = rest.IndexOf("|}");
            text.Append(rest[..open]);
            marks.Add((rest[(open + 2)..colon].ToString(), new TextSpan(text.Length, close - colon - 1)));
            text.Append(rest[(colon + 1)..close]);
            rest = rest[(close + 2)..];
        }

        return (text.Append(rest).ToString(), marks);
    }

    /// <summary>Hands a fix-all the diagnostics found before it.</summary>
    /// <param name="diagnostics">The diagnostics of the document.</param>
    private sealed class KnownDiagnostics(ImmutableArray<Diagnostic> diagnostics) : FixAllContext.DiagnosticProvider
    {
        /// <inheritdoc/>
        public override Task<IEnumerable<Diagnostic>> GetAllDiagnosticsAsync(Project project, CancellationToken cancellationToken)
            => Task.FromResult<IEnumerable<Diagnostic>>(diagnostics);

        /// <inheritdoc/>
        public override Task<IEnumerable<Diagnostic>> GetDocumentDiagnosticsAsync(Document document, CancellationToken cancellationToken)
            => Task.FromResult<IEnumerable<Diagnostic>>(diagnostics);

        /// <inheritdoc/>
        public override Task<IEnumerable<Diagnostic>> GetProjectDiagnosticsAsync(Project project, CancellationToken cancellationToken)
            => Task.FromResult<IEnumerable<Diagnostic>>([]);
    }
}
