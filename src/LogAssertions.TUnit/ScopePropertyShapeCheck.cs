using System.Collections.Generic;
using System.Linq;
using LogAssertions;
using Microsoft.Extensions.Logging.Testing;

namespace LogAssertions.TUnit;

/// <summary>
/// Finds a <c>WithScopeProperty</c> check whose key appears only in a scope shape the filter does not read, when records
/// that satisfy the rest of the chain carry that key in the unread shape.
/// </summary>
internal static class ScopePropertyShapeCheck
{
    /// <summary>Describes the first scope-property check of <paramref name="filters"/> (a conjunction) whose key is
    /// carried only in an unread shape on at least one record that satisfies the conjunction without that check, or
    /// returns <see langword="null"/> when there is none.</summary>
    /// <param name="filters">The filters of the conjunction.</param>
    /// <param name="records">The collected records.</param>
    /// <returns>The explanation, or <see langword="null"/>.</returns>
    internal static string? Describe(IEnumerable<ILogRecordFilter> filters, IReadOnlyList<FakeLogRecord> records)
    {
        var scopeKeys = ScopePropertyFilter.In(filters).Select(static filter => filter.Key).ToList();
        if (scopeKeys.Count is 0)
            return null;

        var withoutScope = LogFilter.All(CollectWithoutScopeProperty(filters).ToArray());
        if (records.Count is 0 || records.All(record => !withoutScope.Matches(record)))
            return null;

        foreach (var key in scopeKeys)
        {
            var candidates = records.Where(record => withoutScope.Matches(record)).ToList();
            if (candidates.Exists(record => ScopePropertyShape.PairScopesCarryKey(record, key)))
                continue;

            string? scopeTypeName = null;
            var unreadCount = 0;
            foreach (var record in candidates)
            {
                if (ScopePropertyShape.WrongShapeScopeTypeName(record, key) is not { } name)
                    continue;

                scopeTypeName = name;
                unreadCount++;
            }

            if (scopeTypeName is null)
                continue;

            return ScopePropertyShape.WithScopePropertyWrongShapeHeadline(key, scopeTypeName, unreadCount);
        }

        return null;
    }

    /// <summary>Collects the filters of a conjunction other than <see cref="ScopePropertyFilter"/>.</summary>
    /// <param name="filters">The filters of the conjunction.</param>
    /// <returns>The filters.</returns>
    private static IEnumerable<ILogRecordFilter> CollectWithoutScopeProperty(IEnumerable<ILogRecordFilter> filters)
    {
        foreach (var filter in filters)
        {
            if (filter is AndFilter conjunction)
            {
                foreach (var child in CollectWithoutScopeProperty(conjunction.Children))
                    yield return child;
            }
            else if (filter is not ScopePropertyFilter)
            {
                yield return filter;
            }
        }
    }
}
