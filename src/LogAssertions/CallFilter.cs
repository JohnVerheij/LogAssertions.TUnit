using Microsoft.Extensions.Logging.Testing;

namespace LogAssertions;

/// <summary>
/// The filter of <see cref="LogFilter.MatchingCall"/>: records that match one captured call exactly. Its own type, so a
/// chain can tell which definition it matches and check its property keys against the records of that definition.
/// </summary>
/// <param name="call">The captured call.</param>
internal sealed class CallFilter(LogCall call) : ILogRecordFilter
{
    /// <summary>The definition of the captured call.</summary>
    internal LogDefinition Definition => call.Definition;

    /// <inheritdoc/>
    public bool Matches(FakeLogRecord record) => call.MatchesCall(record);

    /// <inheritdoc/>
    public string Description { get; } = "Call " + call.ToString() + " with supplied argument values";
}
