using System.Linq;
using Microsoft.CodeAnalysis;
using Microsoft.CodeAnalysis.CSharp;
using Microsoft.CodeAnalysis.CSharp.Syntax;

namespace LogAssertions.CodeFixes;

/// <summary>A call in an assertion chain, written as <c>receiver.Name(arguments)</c>.</summary>
internal readonly struct ChainCall
{
    /// <summary>Initializes the call.</summary>
    /// <param name="call">The call.</param>
    /// <param name="member">Its receiver and name.</param>
    private ChainCall(InvocationExpressionSyntax call, MemberAccessExpressionSyntax member)
    {
        Call = call;
        Member = member;
    }

    /// <summary>The call.</summary>
    internal InvocationExpressionSyntax Call { get; }

    /// <summary>Its receiver and name.</summary>
    internal MemberAccessExpressionSyntax Member { get; }

    /// <summary>Returns the call a node is.</summary>
    /// <param name="node">The node, a call on a member access: the analyzer reports no other.</param>
    /// <returns>The call.</returns>
    internal static ChainCall Of(SyntaxNode node)
        => new(
            node.DescendantNodesAndSelf().OfType<InvocationExpressionSyntax>().First(),
            node.ChildNodes().OfType<MemberAccessExpressionSyntax>().First());

    /// <summary>Returns the call whose name and arguments are at a location the analyzer reported.</summary>
    /// <param name="root">The root of the document's tree.</param>
    /// <param name="location">The location.</param>
    /// <returns>The call.</returns>
    internal static ChainCall At(SyntaxNode root, Location location)
        => Of(root.FindToken(location.SourceSpan.Start).Parent!.Ancestors()
            .First(node => node is InvocationExpressionSyntax && node.Span.End == location.SourceSpan.End));

    /// <summary>Returns whether nothing but white space stands between the parentheses: no comment or directive that is lost
    /// with the arguments. What stands before them stays, with the receiver and the name.</summary>
    /// <returns><see langword="true"/> when so.</returns>
    internal bool CanChangeArguments() => HasOnlyWhiteSpaceFrom(Call.ArgumentList.SpanStart);

    /// <summary>Returns whether nothing but white space stands between the receiver and the end of the call: no comment or
    /// directive that is lost with the call.</summary>
    /// <returns><see langword="true"/> when so.</returns>
    internal bool CanBeRemoved() => HasOnlyWhiteSpaceFrom(Member.Expression.Span.End);

    /// <summary>Returns whether nothing but white space stands between a position and the end of the call.</summary>
    /// <param name="start">The position.</param>
    /// <returns><see langword="true"/> when so.</returns>
    private bool HasOnlyWhiteSpaceFrom(int start)
    {
        var end = Call.Span.End;
        return Call.DescendantTrivia()
            .Where(trivia => trivia.SpanStart >= start && trivia.Span.End <= end)
            .All(static trivia => trivia.IsKind(SyntaxKind.WhitespaceTrivia) || trivia.IsKind(SyntaxKind.EndOfLineTrivia));
    }
}
