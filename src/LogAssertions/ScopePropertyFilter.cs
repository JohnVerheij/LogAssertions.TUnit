using System;
using System.Collections.Generic;
using System.Linq;
using Microsoft.Extensions.Logging.Testing;

namespace LogAssertions;

/// <summary>
/// The filter of each <c>LogFilter.WithScopeProperty</c> overload: a check on a scope property under one key. Its own
/// type, so a failure can name a scope of another shape that carries its key.
/// </summary>
/// <param name="key">The scope-property key the filter reads.</param>
/// <param name="predicate">The predicate to evaluate against each record.</param>
/// <param name="description">The text rendered into failure-message expectation lines.</param>
internal sealed class ScopePropertyFilter(string key, Func<FakeLogRecord, bool> predicate, string description)
    : ILogRecordFilter
{
    /// <summary>The scope-property key the filter reads.</summary>
    internal string Key { get; } = key;

    /// <inheritdoc/>
    public bool Matches(FakeLogRecord record) => predicate(record);

    /// <inheritdoc/>
    public string Description { get; } = description;

    /// <summary>Returns a note for <paramref name="record"/> when it carries <see cref="Key"/> in a scope shape
    /// that <see cref="LogFilter.WithScopeProperty(string)"/> does not read, or <see langword="null"/>.</summary>
    /// <param name="record">The record.</param>
    /// <param name="cache">What the scopes of the failure hold, shared by its notes.</param>
    /// <returns>The note line, or <see langword="null"/>.</returns>
    internal string? NoteFor(FakeLogRecord record, ScopeShapeCache cache) => ScopePropertyShape.UnreadShapeNote(record, Key, cache);

    /// <summary>Returns the <see cref="ScopePropertyFilter"/>s of <paramref name="filters"/>, also inside conjunctions
    /// (not inside a negation).</summary>
    /// <param name="filters">The filters of a chain.</param>
    /// <returns>The filters, in chain order.</returns>
    internal static IEnumerable<ScopePropertyFilter> In(IEnumerable<ILogRecordFilter> filters)
        => filters.SelectMany(static filter => filter switch
        {
            ScopePropertyFilter scope => [scope],
            AndFilter conjunction => In(conjunction.Children),
            _ => [],
        });

    /// <summary>Returns <see langword="true"/> when <paramref name="filters"/> hold a <see cref="ScopePropertyFilter"/>,
    /// also inside conjunctions (not inside a negation), without allocating.</summary>
    /// <param name="filters">The filters of a chain.</param>
    /// <returns><see langword="true"/> when the chain has a scope-property check.</returns>
    internal static bool AnyIn(IReadOnlyList<ILogRecordFilter> filters)
    {
        for (var i = 0; i < filters.Count; i++)
        {
            if (filters[i] is ScopePropertyFilter || (filters[i] is AndFilter conjunction && AnyIn(conjunction.Children)))
                return true;
        }

        return false;
    }
}
