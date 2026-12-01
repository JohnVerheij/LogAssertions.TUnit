using System;
using Microsoft.Extensions.Logging.Testing;

namespace LogAssertions;

/// <summary>
/// The filter of each <c>LogFilter.WithProperty</c> overload: a check on the structured-state value under one key. Its own
/// type, so a chain can tell which keys it checks and compare them with the definitions it matches.
/// </summary>
/// <param name="key">The structured-state key the filter reads.</param>
/// <param name="predicate">The predicate to evaluate against each record.</param>
/// <param name="description">The text rendered into failure-message expectation lines.</param>
internal sealed class PropertyFilter(string key, Func<FakeLogRecord, bool> predicate, string description) : ILogRecordFilter
{
    /// <summary>The structured-state key the filter reads.</summary>
    internal string Key { get; } = key;

    /// <inheritdoc/>
    public bool Matches(FakeLogRecord record) => predicate(record);

    /// <inheritdoc/>
    public string Description { get; } = description;
}
