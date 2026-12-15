using System;
using System.Collections.Generic;
using System.Linq;
using LogAssertions;
using Microsoft.Extensions.Logging.Testing;

namespace LogAssertions.TUnit;

/// <summary>
/// The line a failure with too few matches adds when captured records carry a <c>WithScopeProperty</c> key in a scope
/// shape the filter does not read. Asked only once the assertion has failed, and it changes nothing about the failure. It
/// states facts about those scopes alone: no filter of the chain runs (so no predicate of the test runs), no pair scope is
/// read, and it says nothing about whether a record would match.
/// </summary>
internal static class ScopePropertyShapeCheck
{
    /// <summary>Describes the first scope-property check of <paramref name="conjunction"/> whose key captured records
    /// carry in scope shapes the filter does not read, counted per scope type (a record with the key in more than one
    /// such scope counts once, under all their types together). A fact about those scopes alone: no pair scope and no
    /// filter is read for it. Returns <see langword="null"/> when no record carries a key so, also when the conjunction
    /// has no scope-property check.</summary>
    /// <param name="conjunction">The filters of the conjunction (a chain, or one step of a sequence).</param>
    /// <param name="records">The collected records.</param>
    /// <returns>The line, or <see langword="null"/>.</returns>
    internal static string? Describe(IReadOnlyList<ILogRecordFilter> conjunction, IReadOnlyList<FakeLogRecord> records)
    {
        if (!ScopePropertyFilter.AnyIn(conjunction))
            return null;

        foreach (var key in ScopePropertyFilter.In(conjunction).Select(static check => check.Key))
        {
            List<KeyValuePair<IReadOnlyList<string>, int>> shapes = [];
            foreach (var record in records)
            {
                if (ScopePropertyShape.WrongShapeScopeTypeNames(record, key) is { } types)
                    Count(shapes, types);
            }

            if (shapes.Count > 0)
                return ScopePropertyShape.UnreadShapeLine(key, shapes);
        }

        return null;
    }

    /// <summary>Adds one record to the count of the set <paramref name="types"/>.</summary>
    /// <param name="shapes">The counts per set of scope type names, in the order the sets are first seen.</param>
    /// <param name="types">The unread scope type names of the record.</param>
    private static void Count(List<KeyValuePair<IReadOnlyList<string>, int>> shapes, IReadOnlyList<string> types)
    {
        var index = shapes.FindIndex(shape => shape.Key.SequenceEqual(types, StringComparer.Ordinal));
        if (index < 0)
            shapes.Add(new(types, 1));
        else
            shapes[index] = new(shapes[index].Key, shapes[index].Value + 1);
    }
}
