using System.Collections.Generic;
using System.Collections.Immutable;
using System.Composition;
using System.Linq;
using System.Threading;
using System.Threading.Tasks;
using LogAssertions.Generator;
using Microsoft.CodeAnalysis;
using Microsoft.CodeAnalysis.CodeActions;
using Microsoft.CodeAnalysis.CodeFixes;
using Microsoft.CodeAnalysis.CSharp;
using Microsoft.CodeAnalysis.CSharp.Syntax;
using Microsoft.CodeAnalysis.Editing;
using Microsoft.CodeAnalysis.Simplification;

namespace LogAssertions.CodeFixes;

/// <summary>
/// Fixes <c>LOGA007</c>: <c>Containing("shipped", StringComparison.Ordinal)</c> becomes
/// <c>Matching(OrderLogLogDefinitions.Shipped)</c>, or <c>MatchingAny(first, second)</c> for two definitions, with a using
/// directive for the namespace of the generated class where the file needs one. The other text checks of the same check
/// that the definitions make redundant are removed. No fix is offered when a definition is not generated yet, nor when a
/// comment or directive would be lost: one between the parentheses, or in a call that the fix removes.
/// </summary>
[ExportCodeFixProvider(LanguageNames.CSharp, Name = nameof(TextMatchCodeFixProvider))]
[Shared]
public sealed class TextMatchCodeFixProvider : CodeFixProvider
{
    /// <summary>The title of the code action, also its equivalence key.</summary>
    private const string Title = "Match the log definition";

    /// <inheritdoc/>
    public override ImmutableArray<string> FixableDiagnosticIds { get; } = [GeneratorDiagnostics.TextMatchId];

    /// <inheritdoc/>
    public override FixAllProvider GetFixAllProvider() => FixAllProvider.Create(FixAllAsync);

    /// <inheritdoc/>
    public override async Task RegisterCodeFixesAsync(CodeFixContext context)
    {
        var root = await context.Document.GetSyntaxRootAsync(context.CancellationToken).ConfigureAwait(false);
        foreach (var diagnostic in context.Diagnostics.Where(diagnostic => IsFixable(root!, diagnostic)))
        {
            context.RegisterCodeFix(
                CodeAction.Create(Title, cancellationToken => FixAsync(context.Document, [diagnostic], cancellationToken), Title),
                diagnostic);
        }
    }

    /// <summary>Fixes every diagnostic of a document that has a fix, in one edit.</summary>
    /// <param name="context">The context of the fix-all.</param>
    /// <param name="document">The document.</param>
    /// <param name="diagnostics">Its diagnostics.</param>
    /// <returns>The fixed document.</returns>
    private static async Task<Document?> FixAllAsync(FixAllContext context, Document document, ImmutableArray<Diagnostic> diagnostics)
    {
        var root = await document.GetSyntaxRootAsync(context.CancellationToken).ConfigureAwait(false);
        return await FixAsync(document, diagnostics.Where(diagnostic => IsFixable(root!, diagnostic)), context.CancellationToken).ConfigureAwait(false);
    }

    /// <summary>Fixes diagnostics that have a fix, in one edit.</summary>
    /// <param name="document">The document.</param>
    /// <param name="diagnostics">The diagnostics.</param>
    /// <param name="cancellationToken">The fix's token.</param>
    /// <returns>The fixed document.</returns>
    private static async Task<Document> FixAsync(Document document, IEnumerable<Diagnostic> diagnostics, CancellationToken cancellationToken)
    {
        var editor = await DocumentEditor.CreateAsync(document, cancellationToken).ConfigureAwait(false);
        foreach (var diagnostic in diagnostics)
        {
            var definitions = Definitions(editor, diagnostic);
            editor.ReplaceNode(ChainCall.At(editor.OriginalRoot, diagnostic.Location).Call, (current, _) => Match(ChainCall.Of(current), definitions));
            foreach (var redundant in diagnostic.AdditionalLocations)
            {
                editor.ReplaceNode(ChainCall.At(editor.OriginalRoot, redundant).Call, static (current, _) => Removed(ChainCall.Of(current)));
            }
        }

        return editor.GetChangedDocument();
    }

    /// <summary>Returns whether a diagnostic has a fix: the analyzer names the generated definitions, and no comment or
    /// directive would be lost.</summary>
    /// <param name="root">The root of the document's tree.</param>
    /// <param name="diagnostic">The diagnostic.</param>
    /// <returns><see langword="true"/> when it has.</returns>
    private static bool IsFixable(SyntaxNode root, Diagnostic diagnostic)
        => diagnostic.Properties.ContainsKey(TextMatchAnalyzer.DefinitionsProperty)
        && ChainCall.At(root, diagnostic.Location).CanChangeArguments()
        && diagnostic.AdditionalLocations.All(location => ChainCall.At(root, location).CanBeRemoved());

    /// <summary>Returns the definitions a diagnostic names, as expressions.</summary>
    /// <param name="editor">The editor of the document.</param>
    /// <param name="diagnostic">The diagnostic.</param>
    /// <returns>The expressions: each the generated class, which a using directive brings in where needed, and its
    /// field.</returns>
    private static SyntaxNode[] Definitions(DocumentEditor editor, Diagnostic diagnostic)
    {
        var compilation = editor.SemanticModel.Compilation;
        return [.. diagnostic.Properties[TextMatchAnalyzer.DefinitionsProperty]!.Split(TextMatchAnalyzer.DefinitionSeparator).Select(definition =>
        {
            var dot = definition.LastIndexOf('.');
            var generated = compilation.GetTypesByMetadataName(definition.Substring(0, dot))
                .First(type => compilation.IsSymbolAccessibleWithin(type, compilation.Assembly));
            return editor.Generator
                .MemberAccessExpression(editor.Generator.TypeExpression(generated), definition.Substring(dot + 1))
                .WithAdditionalAnnotations(Simplifier.Annotation, Simplifier.AddImportsAnnotation);
        })];
    }

    /// <summary>Returns a text check rewritten to match definitions.</summary>
    /// <param name="check">The text check.</param>
    /// <param name="definitions">The definitions.</param>
    /// <returns>The rewritten call.</returns>
    private static InvocationExpressionSyntax Match(ChainCall check, SyntaxNode[] definitions)
    {
        var name = SyntaxFactory.IdentifierName(definitions.Length > 1 ? "MatchingAny" : "Matching").WithTriviaFrom(check.Member.Name);
        var arguments = SyntaxFactory.SeparatedList(definitions.OfType<ExpressionSyntax>().Select(SyntaxFactory.Argument));
        return check.Call
            .WithExpression(check.Member.WithName(name))
            .WithArgumentList(SyntaxFactory.ArgumentList(arguments).WithTriviaFrom(check.Call.ArgumentList));
    }

    /// <summary>Returns the receiver of a call, in the call's place.</summary>
    /// <param name="check">The call.</param>
    /// <returns>The receiver, with the trivia after the call.</returns>
    private static ExpressionSyntax Removed(ChainCall check)
        => check.Member.Expression.WithTrailingTrivia(check.Call.GetTrailingTrivia());
}
