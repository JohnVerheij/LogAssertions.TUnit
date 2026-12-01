using Microsoft.Extensions.Logging.Testing;

namespace LogAssertions;

/// <summary>
/// The filter of <see cref="LogFilter.Matching(LogDefinition)"/>: records carrying the identity of one definition. Its own
/// type, so a chain can tell which definitions it matches and check its property keys against them.
/// </summary>
/// <param name="definition">The definition.</param>
internal sealed class DefinitionFilter(LogDefinition definition) : ILogRecordFilter
{
    /// <summary>The definition whose records the filter accepts.</summary>
    internal LogDefinition Definition { get; } = definition;

    /// <inheritdoc/>
    public bool Matches(FakeLogRecord record) => Definition.MatchesIdentity(record);

    /// <inheritdoc/>
    public string Description { get; } = "Definition " + definition.ToString();
}
