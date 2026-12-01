using System;
using System.Collections.Generic;
using System.Globalization;
using System.Linq;
using Microsoft.Extensions.Logging.Testing;

namespace LogAssertions;

/// <summary>
/// The filter of <see cref="LogFilter.ContainingAnywhere"/>: records that carry a substring anywhere. Its own type, so a
/// failure can name, under each record it lists, where the substring was found.
/// </summary>
/// <param name="substring">The substring to look for.</param>
/// <param name="comparison">The string comparison.</param>
internal sealed class AnywhereFilter(string substring, StringComparison comparison) : ILogRecordFilter
{
    /// <inheritdoc/>
    public bool Matches(FakeLogRecord record) => RecordText.Contains(record, substring, comparison);

    /// <inheritdoc/>
    public string Description { get; } = string.Format(
        CultureInfo.InvariantCulture,
        "Message, property values, scopes or exception messages contain \"{0}\" ({1})",
        substring,
        comparison);

    /// <summary>Returns the line that says where the substring occurs in <paramref name="record"/>, such as
    /// <c>found "hunter2" in: property Password, exception FormatException (inner, depth 1)</c>, or
    /// <see langword="null"/> when it does not occur.</summary>
    /// <param name="record">The record.</param>
    /// <returns>The line, or <see langword="null"/>.</returns>
    internal string? FoundIn(FakeLogRecord record)
    {
        var locations = RecordText.Locate(record, substring, comparison);
        return locations.Count is 0
            ? null
            : "found \"" + LogAssertionRendering.SingleLine(LogAssertionRendering.Cap(substring)) + "\" in: " + string.Join(", ", locations);
    }

    /// <summary>Returns the <see cref="AnywhereFilter"/>s of <paramref name="filters"/>, also inside conjunctions and
    /// disjunctions (not inside a negation, whose records do not carry the substring).</summary>
    /// <param name="filters">The filters of a chain.</param>
    /// <returns>The filters, in chain order.</returns>
    internal static IEnumerable<AnywhereFilter> In(IEnumerable<ILogRecordFilter> filters)
        => filters.SelectMany(static filter => filter switch
        {
            AnywhereFilter anywhere => [anywhere],
            AndFilter conjunction => In(conjunction.Children),
            OrFilter disjunction => In(disjunction.Children),
            _ => [],
        });
}
