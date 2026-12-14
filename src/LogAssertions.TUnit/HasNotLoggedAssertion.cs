using System;
using System.Collections.Generic;
using System.Globalization;
using System.Text;
using System.Threading.Tasks;
using Microsoft.Extensions.Logging.Testing;
using TUnit.Assertions.Attributes;
using TUnit.Assertions.Core;

namespace LogAssertions.TUnit;

/// <summary>
/// TUnit assertion that verifies a <see cref="FakeLogCollector"/> does <em>not</em> contain
/// matching log records. Inherits filter chaining from <see cref="LogAssertionBase{TSelf}"/>;
/// the expectation is fixed at zero matches (no terminators).
/// </summary>
[AssertionExtension("HasNotLogged")]
public sealed class HasNotLoggedAssertion : LogAssertionBase<HasNotLoggedAssertion>
{
    /// <summary>Initializes a negative log assertion. Called by the TUnit source generator.</summary>
    /// <param name="context">The assertion context supplied by TUnit.</param>
    public HasNotLoggedAssertion(AssertionContext<FakeLogCollector> context) : base(context) { }

    /// <inheritdoc/>
    protected override Task<AssertionResult> CheckAsync(EvaluationMetadata<FakeLogCollector> metadata)
    {
        if (metadata.Exception is not null)
        {
            return Task.FromResult(AssertionResult.Failed(
                $"threw {metadata.Exception.GetType().Name}", metadata.Exception));
        }

        var collector = metadata.Value;
        if (collector is null)
            return Task.FromResult(AssertionResult.Failed("collector was null"));

        var snapshot = collector.GetSnapshot();

        // A property check whose key none of the matched definitions' records carries would let the absence pass
        // without testing it.
        if (DescribeUnreachableKey(snapshot) is { } unreachable)
            return Task.FromResult(AssertionResult.Failed(unreachable));

        if (DescribeUnreadScopeShape(snapshot) is { } unreadScope)
            return Task.FromResult(AssertionResult.Failed(BuildChainFailureMessage(unreadScope, snapshot)));

        var matchCount = CountMatches(snapshot);

        if (matchCount is 0)
        {
            // Guard against a false green: when the chain's level filters restrict it to records
            // below the collector's capture floor, nothing at that level was ever captured, so a
            // zero match count is vacuous rather than a genuine absence.
            return Task.FromResult(
                TryDescribeVacuousFloor(collector, out var vacuousMessage)
                    ? AssertionResult.Failed(vacuousMessage)
                    : AssertionResult.Passed);
        }

        return Task.FromResult(AssertionResult.Failed(BuildMatchesFailureMessage(
            string.Create(CultureInfo.InvariantCulture, $"{matchCount} record(s) matched"), GetMatches(snapshot), snapshot)));
    }

    /// <inheritdoc/>
    protected override string GetExpectation()
    {
        StringBuilder sb = new();
        sb.Append("no log record(s) to have been logged");
        AppendFilterSummary(sb);
        return sb.ToString();
    }
}
