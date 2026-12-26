using System;
using System.Collections.Generic;
using System.Collections.Immutable;
using System.Linq;
using Microsoft.CodeAnalysis;
using Microsoft.CodeAnalysis.CSharp.Syntax;
using Microsoft.CodeAnalysis.Operations;
using Microsoft.CodeAnalysis.Text;

namespace LogAssertions.Generator;

/// <summary>A text check of a log assertion (<c>Containing</c>, <c>ContainingAll</c>, <c>ContainingAny</c>), or its opposite
/// (<c>NotContaining</c>), whose texts are constants and whose comparison is ordinal. One that compares by culture is not
/// read, as its result depends on the culture of the test run: with a Turkish one, <c>"SHIPPED"</c> does not contain
/// <c>"shipped"</c>, case ignored.</summary>
internal sealed class TextCheck
{
    /// <summary>The names of the text checks.</summary>
    private static readonly ImmutableHashSet<string> Names =
        ImmutableHashSet.Create(StringComparer.Ordinal, "Containing", "ContainingAll", "ContainingAny");

    /// <summary>The name of the opposite of a text check.</summary>
    private const string Opposite = "NotContaining";

    /// <summary>The value of <see cref="StringComparison.Ordinal"/>.</summary>
    private const int Ordinal = 4;

    /// <summary>The value of <see cref="StringComparison.OrdinalIgnoreCase"/>.</summary>
    private const int OrdinalIgnoreCase = 5;

    /// <summary>The texts.</summary>
    private readonly ImmutableArray<string> _texts;

    /// <summary>Whether the comparison ignores case.</summary>
    private readonly bool _ignoreCase;

    /// <summary>Whether one of the texts is enough (<c>ContainingAny</c>).</summary>
    private readonly bool _any;

    /// <summary>The name of the method in the call.</summary>
    private readonly SimpleNameSyntax _name;

    /// <summary>Initializes the check.</summary>
    /// <param name="call">The call.</param>
    /// <param name="name">The name of the method in the call.</param>
    /// <param name="texts">The texts.</param>
    /// <param name="ignoreCase">Whether the comparison ignores case.</param>
    private TextCheck(IInvocationOperation call, SimpleNameSyntax name, ImmutableArray<string> texts, bool ignoreCase)
    {
        Call = call;
        _name = name;
        _texts = texts;
        _ignoreCase = ignoreCase;
        _any = LogChain.Calls(call, "ContainingAny");
    }

    /// <summary>The call.</summary>
    internal IInvocationOperation Call { get; }

    /// <summary>The location of the call in its chain: its name and its arguments.</summary>
    internal Location Location => Location.Create(_name.SyntaxTree, TextSpan.FromBounds(_name.SpanStart, Call.Syntax.Span.End));

    /// <summary>Reads a text check.</summary>
    /// <param name="call">A call.</param>
    /// <returns>The check, or <see langword="null"/> when the call is not a text check, is not written as
    /// <c>receiver.Name(arguments)</c>, a text is not a constant, or the comparison is not a constant or not ordinal.</returns>
    internal static TextCheck? Read(IInvocationOperation call) => Names.Contains(call.TargetMethod.Name) ? ReadTexts(call) : null;

    /// <summary>Returns whether a call is a text check, or its opposite, that can be read, and that does not tell the methods
    /// apart that are left: each of them passes it by its template, or none does and its texts are in values.</summary>
    /// <param name="call">A call of a check.</param>
    /// <param name="methods">The methods that are left.</param>
    /// <returns><see langword="false"/> for any other call, and for a check with a text that some of the methods have, and that
    /// does not leave out the others because it does not say which template it is from (see
    /// <see cref="IsFromATemplate"/>).</returns>
    internal static bool Reads(IInvocationOperation call, List<TemplateDefinition> methods)
        => (Names.Contains(call.TargetMethod.Name) || LogChain.Calls(call, Opposite))
        && ReadTexts(call) is { } check
        && check.Parts().DefaultIfEmpty(check).All(text => methods.TrueForAll(text.IsPassedBy) || !methods.Exists(text.IsPassedBy));

    /// <summary>Returns a check per text of a <c>ContainingAll</c>, as each of them says something about the line.</summary>
    /// <returns>The checks; none for a check with one text, or with a choice between texts.</returns>
    internal IEnumerable<TextCheck> Parts()
        => _any || _texts.Length is 1 ? [] : _texts.Select(text => new TextCheck(Call, _name, [text], _ignoreCase));

    /// <summary>Returns whether a call takes no record of a method: a <c>NotContaining</c> with a text that is in the
    /// static text of its template.</summary>
    /// <param name="call">A call of a check.</param>
    /// <param name="template">The method.</param>
    /// <returns><see langword="true"/> when it takes none.</returns>
    internal static bool Excludes(IInvocationOperation call, TemplateDefinition template)
        => LogChain.Calls(call, Opposite) && ReadTexts(call) is { } excluded && excluded.IsPassedBy(template);

    /// <summary>Reads the texts and the comparison of a call.</summary>
    /// <param name="call">A call with the name of a text check, or of its opposite.</param>
    /// <returns>The check, or <see langword="null"/> (see <see cref="Read"/>).</returns>
    private static TextCheck? ReadTexts(IInvocationOperation call)
    {
        if (NameOf(call) is not { } name)
            return null;

        var (values, comparison) = Arguments(call);
        var texts = values.Select(static value => value.ConstantValue.Value).OfType<string>().ToImmutableArray();
        return comparison is { } kind and (Ordinal or OrdinalIgnoreCase) && texts.Length > 0 && texts.Length == values.Length
            ? new TextCheck(call, name, texts, ignoreCase: kind is OrdinalIgnoreCase)
            : null;
    }

    /// <summary>Returns the name of a filter as the test writes it.</summary>
    /// <param name="call">The call.</param>
    /// <returns>The name, or <see langword="null"/> when the call is not of the adapter or not written as
    /// <c>receiver.Name(arguments)</c>.</returns>
    private static SimpleNameSyntax? NameOf(IInvocationOperation call)
        => LogChain.IsFromAdapter(call.TargetMethod) && call.Syntax is InvocationExpressionSyntax { Expression: MemberAccessExpressionSyntax { Name: var name } }
            ? name
            : null;

    /// <summary>Returns the texts and the comparison of a call: <c>Containing(text, comparison)</c> and its opposite take
    /// one text, the others <c>(comparison, texts)</c>.</summary>
    /// <param name="call">The call.</param>
    /// <returns>The values of the texts, and the comparison when it is a constant.</returns>
    private static (ImmutableArray<IOperation> Values, int? Comparison) Arguments(IInvocationOperation call)
        => LogChain.Calls(call, "Containing") || LogChain.Calls(call, Opposite)
            ? ([LogChain.ArgumentOf(call, 0)], LogChain.ConstantOf(call, 1) as int?)
            : (LogChain.ElementsOf(call, 1), LogChain.ConstantOf(call, 0) as int?);

    /// <summary>Returns the methods whose every record passes the check, by the static text of their templates. Nothing when a
    /// text does not say which template it is from (see <see cref="IsFromATemplate"/>).</summary>
    /// <param name="templates">The visible templates.</param>
    /// <returns>The methods.</returns>
    internal IEnumerable<TemplateDefinition> Explains(ImmutableArray<TemplateDefinition> templates)
        => _texts.All(IsFromATemplate) ? templates.Where(IsPassedBy) : [];

    /// <summary>Returns whether methods have one text of a <c>ContainingAny</c> in their templates and miss another, which is
    /// there for another record then. When they have none of the texts, all are in values.</summary>
    /// <param name="methods">The methods that are left.</param>
    /// <returns><see langword="true"/> when so.</returns>
    internal bool IsPartlyCoveredBy(List<TemplateDefinition> methods)
        => _any
        && methods.Exists(IsPassedBy)
        && !_texts.All(text => methods.Exists(method => StaticText.Contains(method.StaticText, text, _ignoreCase)));

    /// <summary>Returns whether every record of a method passes the check, by the static text of its template.</summary>
    /// <param name="template">The method.</param>
    /// <returns><see langword="true"/> when it does.</returns>
    internal bool IsPassedBy(TemplateDefinition template)
        => _any
            ? _texts.Any(text => StaticText.Contains(template.StaticText, text, _ignoreCase))
            : _texts.All(text => StaticText.Contains(template.StaticText, text, _ignoreCase));

    /// <summary>Returns whether a text can be taken for a part of a template. Not one without a letter or digit, which any
    /// line has, and not one code name, such as <c>GetOrderStatus</c>: a line that holds the name of a method or type
    /// usually has it from a value (<c>{Operation} failed</c>), so the template that spells it out is another one.</summary>
    /// <param name="text">The text.</param>
    /// <returns><see langword="true"/> when it can.</returns>
    private static bool IsFromATemplate(string text)
        => text.Any(char.IsLetterOrDigit) && !(IsOneWord(text) && HasInnerCapital(text));

    /// <summary>Returns whether a text has only letters and digits.</summary>
    /// <param name="text">The text.</param>
    /// <returns><see langword="true"/> when so.</returns>
    private static bool IsOneWord(string text) => !text.Any(static c => !char.IsLetterOrDigit(c));

    /// <summary>Returns whether a capital follows a small letter in a text.</summary>
    /// <param name="text">The text.</param>
    /// <returns><see langword="true"/> for <c>GetOrderStatus</c>, not for <c>Reconnected</c> or <c>NYC</c>.</returns>
    private static bool HasInnerCapital(string text)
        => text.Zip(text.Skip(1), static (first, second) => char.IsLower(first) && char.IsUpper(second)).Contains(true);
}
