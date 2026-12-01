using System;
using System.Collections.Generic;
using System.Text;
using System.Threading;
using System.Threading.Tasks;
using Microsoft.Extensions.Logging.Testing;
using TUnit.Assertions.Core;

namespace LogAssertions.TUnit.Tests;

/// <summary>
/// Pins the protected rendering helpers of <see cref="LogAssertionBase{TSelf}"/>, which the package's own assertions no
/// longer call (they add the chain's notes) but which stay part of its surface.
/// </summary>
[Category("Smoke")]
[Timeout(10_000)]
internal sealed class ProtectedHelpersTests
{
    /// <summary>The failure body and the records section render as before.</summary>
    [Test]
    public async Task Helpers_RenderTheCountAndTheRecords(CancellationToken cancellationToken)
    {
        cancellationToken.ThrowIfCancellationRequested();
        FakeLogCollector collector = new();
        DirectLog.Write(new FakeLogger(collector, "Probe"), "one record");
        var snapshot = collector.GetSnapshot();

        var body = Probe.Build(1, snapshot).ReplaceLineEndings("\n");
        StringBuilder sb = new();
        Probe.Append(sb, snapshot);

        await Assert.That(body).IsEqualTo("1 record(s) matched\n\nCaptured records (1 total):\n  [info] Probe: one record\n");
        await Assert.That(sb.ToString().ReplaceLineEndings("\n")).IsEqualTo("  [info] Probe: one record\n");
        await Assert.That(new Probe(new AssertionContext<FakeLogCollector>(collector, new StringBuilder("probe")))).IsNotNull();
    }

    /// <summary>A minimal derived assertion that exposes the protected helpers.</summary>
    /// <param name="context">The assertion context.</param>
    private sealed class Probe(AssertionContext<FakeLogCollector> context) : LogAssertionBase<Probe>(context)
    {
        /// <summary>Calls <see cref="LogAssertionBase{TSelf}.BuildFailureMessage(int, IReadOnlyList{FakeLogRecord})"/>.</summary>
        /// <param name="matchCount">The number of matching records.</param>
        /// <param name="snapshot">The records.</param>
        /// <returns>The failure body.</returns>
        internal static string Build(int matchCount, IReadOnlyList<FakeLogRecord> snapshot) => BuildFailureMessage(matchCount, snapshot);

        /// <summary>Calls <see cref="LogAssertionBase{TSelf}.AppendCapturedRecords"/>.</summary>
        /// <param name="sb">The target.</param>
        /// <param name="snapshot">The records.</param>
        internal static void Append(StringBuilder sb, IReadOnlyList<FakeLogRecord> snapshot) => AppendCapturedRecords(sb, snapshot);

        /// <inheritdoc/>
        protected override Task<AssertionResult> CheckAsync(EvaluationMetadata<FakeLogCollector> metadata) => Task.FromResult(AssertionResult.Passed);

        /// <inheritdoc/>
        protected override string GetExpectation() => "nothing";
    }
}
