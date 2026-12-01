using System.Collections.Generic;
using System.Linq;
using Microsoft.Extensions.Logging.Testing;

namespace LogAssertions;

/// <summary>
/// Conjunction (logical AND) of zero or more child filters. A record matches when every child
/// filter matches; an empty child list matches every record.
/// </summary>
internal sealed class AndFilter(IReadOnlyList<ILogRecordFilter> children) : ILogRecordFilter
{
    /// <summary>The child filters.</summary>
    internal IReadOnlyList<ILogRecordFilter> Children { get; } = children;

    /// <inheritdoc/>
    public bool Matches(FakeLogRecord record) => Children.All(c => c.Matches(record));

    /// <inheritdoc/>
    public string Description { get; } = children.Count is 0
        ? "(any)"
        : "(" + string.Join(" AND ", children.Select(static c => c.Description)) + ")";
}
