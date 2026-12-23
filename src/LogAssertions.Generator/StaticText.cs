using System;
using System.Collections.Immutable;
using System.Linq;
using System.Text;

namespace LogAssertions.Generator;

/// <summary>The static text of a message template: the parts between its placeholders, which every record of the template
/// carries as they are.</summary>
internal static class StaticText
{
    /// <summary>Returns the parts of a template between its placeholders, as the message has them: an escaped brace
    /// (<c>{{</c>, <c>}}</c>) is one brace, and a placeholder ends a part, also between two texts that touch it. An
    /// unclosed brace ends the last part, as a formatter cannot read on (see <see cref="MethodPlaceholders.TemplateNames"/>
    /// for the same rules). A template without a placeholder is not always formatted: a method without parameters logs its
    /// text as it is, with the doubled braces. So an escaped brace ends a part there.</summary>
    /// <param name="template">The template.</param>
    /// <returns>The parts that are not empty, in order.</returns>
    internal static ImmutableArray<string> Of(string template)
    {
        var parts = ImmutableArray.CreateBuilder<string>();
        var part = new StringBuilder();
        var formatted = MethodPlaceholders.TemplateNames(template, trim: false).Count > 0;
        var index = 0;
        while (index < template.Length)
        {
            var current = template[index];
            if (IsDoubledBrace(template, index))
            {
                if (formatted)
                    part.Append(current);
                else
                    EndPart(parts, part);

                index += 2;
                continue;
            }

            if (current is not '{')
            {
                part.Append(current);
                index++;
                continue;
            }

            EndPart(parts, part);
            var close = template.IndexOf('}', index);
            if (close < 0)
                return parts.ToImmutable();

            index = close + 1;
        }

        EndPart(parts, part);
        return parts.ToImmutable();
    }

    /// <summary>Returns whether a text lies in one part of a static text, so that every record of the template carries it. Compared
    /// by ordinal values, also for a check that compares by culture: the culture is the one of the test run, which a
    /// compiler does not know (see <see cref="TextCheck.IsSurelyPassedBy"/>).</summary>
    /// <param name="parts">The parts.</param>
    /// <param name="text">The text.</param>
    /// <param name="ignoreCase">Whether the check ignores case.</param>
    /// <returns><see langword="true"/> when a part contains it.</returns>
    internal static bool Contains(ImmutableArray<string> parts, string text, bool ignoreCase)
    {
        var comparison = ignoreCase ? StringComparison.OrdinalIgnoreCase : StringComparison.Ordinal;
        return parts.Any(part => part.IndexOf(text, comparison) >= 0);
    }

    /// <summary>Returns whether a doubled brace, which stands for one, starts at an index of a template.</summary>
    /// <param name="template">The template.</param>
    /// <param name="index">The index.</param>
    /// <returns><see langword="true"/> for <c>{{</c> and <c>}}</c>.</returns>
    private static bool IsDoubledBrace(string template, int index)
        => template[index] is '{' or '}' && index + 1 < template.Length && template[index + 1] == template[index];

    /// <summary>Adds the part read so far, when it is not empty, and starts the next.</summary>
    /// <param name="parts">Receives the part.</param>
    /// <param name="part">The part read so far.</param>
    private static void EndPart(ImmutableArray<string>.Builder parts, StringBuilder part)
    {
        if (part.Length > 0)
            parts.Add(part.ToString());

        part.Clear();
    }
}
