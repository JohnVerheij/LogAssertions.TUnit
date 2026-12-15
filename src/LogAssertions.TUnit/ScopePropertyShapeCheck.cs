using System;
using System.Collections.Generic;
using System.Linq;
using LogAssertions;
using Microsoft.Extensions.Logging.Testing;

namespace LogAssertions.TUnit;

/// <summary>
/// The lines a failure with too few matches, or one in place of the count, adds when captured records carry a
/// <c>WithScopeProperty</c> key in a scope shape the filter does not read. Asked only once the assertion has failed, and
/// it changes nothing about the failure. It states facts about those scopes alone: no filter of the chain runs (so no
/// predicate of the test runs), no pair scope is read, and it says nothing about whether a record would match.
/// </summary>
internal static class ScopePropertyShapeCheck
{
    /// <summary>Returns <paramref name="headline"/>, followed on the next lines by <see cref="Describe"/>'s lines for
    /// <paramref name="filters"/>, when there are any.</summary>
    /// <param name="headline">The first line of the failure.</param>
    /// <param name="filters">The filters of the conjunction (a chain, or one step of a sequence).</param>
    /// <param name="records">The collected records.</param>
    /// <returns>The headline, with the lines when there are any.</returns>
    internal static string WithLines(string headline, IReadOnlyList<ILogRecordFilter> filters, IReadOnlyList<FakeLogRecord> records)
        => Describe(filters, records) is { } unread ? headline + Environment.NewLine + unread : headline;

    /// <summary>Describes each scope-property key of <paramref name="filters"/> (each key once, in chain order) that
    /// captured records carry in scope shapes the filter does not read, on a line of its own, counted per scope type (a
    /// record with the key in more than one such scope counts once, under all their types together, in whatever order
    /// its scopes have them). A fact about those scopes alone: no pair scope and no filter is read for it, and a scope the
    /// records share is read once per key. Returns <see langword="null"/> when no record carries a key so, also when the
    /// filters hold no scope-property check.</summary>
    /// <param name="filters">The filters of the conjunction (a chain, or one step of a sequence).</param>
    /// <param name="records">The collected records.</param>
    /// <returns>The lines, or <see langword="null"/>.</returns>
    internal static string? Describe(IReadOnlyList<ILogRecordFilter> filters, IReadOnlyList<FakeLogRecord> records)
    {
        if (!ScopePropertyFilter.AnyIn(filters))
            return null;

        ScopeShapeCache cache = new();
        List<string> lines = [];
        foreach (var key in ScopePropertyFilter.In(filters).Select(static check => check.Key).Distinct(StringComparer.Ordinal))
        {
            List<KeyValuePair<IReadOnlyList<string>, int>> shapes = [];
            foreach (var record in records)
            {
                if (cache.WrongShapeScopeTypeNames(record, key) is { } types)
                    Count(shapes, types);
            }

            if (shapes.Count > 0)
                lines.Add(ScopePropertyShape.UnreadShapeLine(key, shapes));
        }

        return lines.Count is 0 ? null : string.Join(Environment.NewLine, lines);
    }

    /// <summary>Adds one record to the count of the set <paramref name="types"/>, whatever the order of its names; a set
    /// keeps the order of the record that showed it first.</summary>
    /// <param name="shapes">The counts per set of scope type names, in the order the sets are first seen.</param>
    /// <param name="types">The unread scope type names of the record, each once.</param>
    private static void Count(List<KeyValuePair<IReadOnlyList<string>, int>> shapes, IReadOnlyList<string> types)
    {
        var index = shapes.FindIndex(shape => SameSet(shape.Key, types));
        if (index < 0)
            shapes.Add(new(types, 1));
        else
            shapes[index] = new(shapes[index].Key, shapes[index].Value + 1);
    }

    /// <summary>Returns <see langword="true"/> when <paramref name="known"/> and <paramref name="types"/> name the same
    /// scope types, compared ordinally, in any order: each lists a name once, so equal counts and containment make equal
    /// sets.</summary>
    /// <param name="known">The names of a set already counted.</param>
    /// <param name="types">The names of a record.</param>
    /// <returns><see langword="true"/> when they are the same set.</returns>
    private static bool SameSet(IReadOnlyList<string> known, IReadOnlyList<string> types)
        => known.Count == types.Count && types.All(type => known.Contains(type, StringComparer.Ordinal));
}
