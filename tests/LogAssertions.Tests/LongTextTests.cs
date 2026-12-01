using System;
using System.Collections;
using System.Collections.Generic;
using System.Globalization;
using System.IO;
using System.Linq;
using System.Threading;
using System.Threading.Tasks;
using LogAssertions;
using LogAssertions.Render;
using Microsoft.Extensions.Logging;
using Microsoft.Extensions.Logging.Testing;

namespace LogAssertions.Tests;

/// <summary>
/// Pins the scope contract and the text cap of failures and dumps (v0.18.0): a scope that is an
/// <c>IEnumerable&lt;KeyValuePair&lt;string, object?&gt;&gt;</c> is read as pairs also when it is not materialized, as
/// logging providers read it; and a failure or dump writes at most 2,000 characters of one text, then how many more there
/// are, while the search reads them all and the snapshot renderer writes them all.
/// </summary>
[Timeout(30_000)]
internal sealed class LongTextTests
{
    /// <summary>The substring the tests look for.</summary>
    private const string Secret = "S3cr3t";

    /// <summary>A text of five million characters with <see cref="Secret"/> at its end.</summary>
    private static readonly string Huge = new string('x', 5_000_000) + Secret;

    /// <summary>Dumps <paramref name="collector"/> and returns the text.</summary>
    /// <param name="collector">The collector.</param>
    /// <returns>The dump.</returns>
    private static string Dump(FakeLogCollector collector)
    {
        using StringWriter writer = new(CultureInfo.InvariantCulture);
        collector.DumpTo(writer);
        return writer.ToString();
    }

    /// <summary>A scope written as an iterator method, or as a class that implements only the scope contract, is read as
    /// pairs: searched, and written as <c>Key=value</c>.</summary>
    [Test]
    public async Task ScopeContract_IsReadAsPairs(CancellationToken cancellationToken)
    {
        cancellationToken.ThrowIfCancellationRequested();
        static IEnumerable<KeyValuePair<string, object?>> Iterator()
        {
            yield return new("Token", Secret);
        }

        foreach (var scope in new object[] { Iterator(), new ContractOnly() })
        {
            FakeLogCollector collector = new();
            FakeLogger logger = new(collector, "Auth");
            using (logger.BeginScope(scope))
                logger.Log(LogLevel.Information, default, "signed in", null, static (state, _) => state);

            await Assert.That(LogFilter.ContainingAnywhere(Secret, StringComparison.Ordinal).Matches(collector.LatestRecord)).IsTrue();
            await Assert.That(Dump(collector)).Contains("    scope: Token=" + Secret, StringComparison.Ordinal);
        }
    }

    /// <summary>A five-million-character scope, message, property value and exception message are each written as their
    /// first 2,000 characters and how many more there are; the search still finds the substring at their end.</summary>
    [Test]
    public async Task LongTexts_AreCappedInTheDumpOnly(CancellationToken cancellationToken)
    {
        cancellationToken.ThrowIfCancellationRequested();
        FakeLogCollector collector = new();
        FakeLogger logger = new(collector, "Big");
        List<KeyValuePair<string, object?>> state = [new("Payload", Huge)];
        using (logger.BeginScope(Huge))
            logger.Log(LogLevel.Error, default, state, new InvalidOperationException(Huge), static (_, _) => Huge);

        var dump = Dump(collector);
        var marker = "... (" + (Huge.Length - 2_000).ToString(CultureInfo.InvariantCulture) + " more characters)";

        await Assert.That(dump.Length).IsLessThan(20_000);
        await Assert.That(dump.Split(marker).Length - 1).IsEqualTo(4);
        await Assert.That(LogFilter.ContainingAnywhere(Secret, StringComparison.Ordinal).Matches(collector.LatestRecord)).IsTrue();
        await Assert.That(LogSnapshotRenderer.Render(collector)).Contains(Huge, StringComparison.Ordinal);
    }

    /// <summary>A text of exactly 2,000 characters is written whole.</summary>
    [Test]
    public async Task TextAtTheLimit_IsWrittenWhole(CancellationToken cancellationToken)
    {
        cancellationToken.ThrowIfCancellationRequested();
        var exact = new string('y', 2_000);

        await Assert.That(LogAssertionRendering.Cap(exact)).IsEqualTo(exact);
        await Assert.That(LogAssertionRendering.Cap(exact + "z")).IsEqualTo(exact + "... (1 more character)");
        await Assert.That(LogAssertionRendering.Cap(exact + "zz")).IsEqualTo(exact + "... (2 more characters)");
    }

    /// <summary>A character of two UTF-16 units that straddles the limit is left out whole, never split; one that ends at
    /// the limit is kept.</summary>
    [Test]
    public async Task SurrogatePair_IsNeverSplit(CancellationToken cancellationToken)
    {
        cancellationToken.ThrowIfCancellationRequested();
        const string Emoji = "\U0001F600";
        var straddling = new string('a', 1_999) + Emoji + "tail";
        var inside = new string('a', 1_998) + Emoji + "tail";

        await Assert.That(LogAssertionRendering.Cap(straddling)).IsEqualTo(new string('a', 1_999) + "... (6 more characters)");
        await Assert.That(LogAssertionRendering.Cap(inside)).IsEqualTo(new string('a', 1_998) + Emoji + "... (4 more characters)");
    }

    /// <summary>A missing key in a pair list, in a scope or in the record's state, is written and named as the word null,
    /// never a crash.</summary>
    [Test]
    public async Task MissingKey_ReadsAsNull(CancellationToken cancellationToken)
    {
        cancellationToken.ThrowIfCancellationRequested();
        FakeLogCollector collector = new();
        FakeLogger logger = new(collector, "Keys");
        List<KeyValuePair<string, object?>> scope = [new(null!, Secret)];
        List<KeyValuePair<string, object?>> state = [new(null!, "state " + Secret)];
        using (logger.BeginScope(scope))
            logger.Log(LogLevel.Information, default, state, null, static (_, _) => "m");

        var dump = Dump(collector);

        await Assert.That(dump).Contains("    props: null=state " + Secret, StringComparison.Ordinal);
        await Assert.That(dump).Contains("    scope: null=" + Secret, StringComparison.Ordinal);
        await Assert.That(string.Join(", ", RecordText.Locate(collector.LatestRecord, Secret, StringComparison.Ordinal)))
            .IsEqualTo("property null, scope value null");
    }

    /// <summary>A scope of pairs that is not materialized stops after 20 pairs in a dump, its total unknown: an endless one
    /// ends, and one of 21 pairs reads <c>... (more)</c>; one of 20 has no marker.</summary>
    [Test]
    public async Task UnmaterializedPairs_StopAfterTheLimit(CancellationToken cancellationToken)
    {
        cancellationToken.ThrowIfCancellationRequested();
        static IEnumerable<KeyValuePair<string, object?>> Pairs(int count)
        {
            for (var i = 0; i < count; i++)
                yield return new("k" + i.ToString(CultureInfo.InvariantCulture), i);
        }

        static string ScopeLine(IEnumerable<KeyValuePair<string, object?>> scope)
        {
            FakeLogCollector collector = new();
            FakeLogger logger = new(collector, "Pairs");
            using (logger.BeginScope(scope))
                logger.Log(LogLevel.Information, default, "m", null, static (state, _) => state);
            return Dump(collector).Split(Environment.NewLine).Single(static line => line.StartsWith("    scope: ", StringComparison.Ordinal));
        }

        await Assert.That(ScopeLine(Pairs(int.MaxValue))).EndsWith("k19=19, ... (more)", StringComparison.Ordinal);
        await Assert.That(ScopeLine(Pairs(21))).EndsWith("k19=19, ... (more)", StringComparison.Ordinal);
        await Assert.That(ScopeLine(Pairs(20))).EndsWith("k19=19", StringComparison.Ordinal);
    }

    /// <summary>The search reads a scope of pairs that is not materialized one pair at a time and stops at the first hit,
    /// so an endless one with a hit ends and nothing is held; a hit before an enumeration that fails as a changed
    /// collection does counts, and without one the scope is read by its own text.</summary>
    [Test]
    public async Task UnmaterializedPairs_AreSearchedOnePairAtATime(CancellationToken cancellationToken)
    {
        cancellationToken.ThrowIfCancellationRequested();
        static IEnumerable<KeyValuePair<string, object?>> FailsAfter(string value)
        {
            yield return new("Token", value);
            throw new InvalidOperationException("Collection was modified.");
        }

        static bool Finds(object scope) => LogFilter.ContainingAnywhere(Secret, StringComparison.Ordinal).Matches(InScope(scope));

        await Assert.That(Finds(Endless(hitAt: 0))).IsTrue();
        await Assert.That(Finds(Endless(hitAt: 100_000))).IsTrue();
        await Assert.That(Finds(FailsAfter(Secret))).IsTrue();
        await Assert.That(Finds(FailsAfter("x"))).IsFalse();
    }

    /// <summary>The places of a hit are named once each, the first 20, then how many more there are; a scope of pairs that
    /// is not materialized is named up to its own first hit, so an endless one with a hit ends here too.</summary>
    [Test]
    public async Task Locations_AreCappedAndALazyScopeEndsAtItsFirstHit(CancellationToken cancellationToken)
    {
        cancellationToken.ThrowIfCancellationRequested();
        Dictionary<string, object?> many = new(StringComparer.Ordinal);
        for (var i = 0; i < 25; i++)
            many["k" + i.ToString("D2", CultureInfo.InvariantCulture)] = Secret;

        var locations = RecordText.Locate(InScope(many), Secret, StringComparison.Ordinal);

        await Assert.That(locations.Count).IsEqualTo(21);
        await Assert.That(locations[19]).IsEqualTo("scope value k19");
        await Assert.That(locations[20]).IsEqualTo("... (5 more)");
        await Assert.That(string.Join(", ", RecordText.Locate(InScope(Endless(hitAt: 3)), Secret, StringComparison.Ordinal)))
            .IsEqualTo("scope value k3");
    }

    /// <summary>A scope of pairs that can be read only once is used up by the first read, as the docs say: a later search
    /// finds no pairs in it.</summary>
    [Test]
    public async Task OneShotPairs_AreUsedUpByTheFirstRead(CancellationToken cancellationToken)
    {
        cancellationToken.ThrowIfCancellationRequested();
        var record = InScope(new OneShot());
        var filter = LogFilter.ContainingAnywhere(Secret, StringComparison.Ordinal);

        await Assert.That(filter.Matches(record)).IsTrue();
        await Assert.That(filter.Matches(record)).IsFalse();
    }

    /// <summary>Returns the record logged inside <paramref name="scope"/>.</summary>
    /// <param name="scope">The scope.</param>
    /// <returns>The record.</returns>
    private static FakeLogRecord InScope(object scope)
    {
        FakeLogCollector collector = new();
        FakeLogger logger = new(collector, "Pairs");
        using (logger.BeginScope(scope))
            logger.Log(LogLevel.Information, default, "m", null, static (state, _) => state);
        return collector.LatestRecord;
    }

    /// <summary>Returns pairs without end, <see cref="Secret"/> as the value of pair <paramref name="hitAt"/>.</summary>
    /// <param name="hitAt">The index of the pair that holds the secret.</param>
    /// <returns>The pairs.</returns>
    private static IEnumerable<KeyValuePair<string, object?>> Endless(int hitAt)
    {
        for (var i = 0; i < int.MaxValue; i++)
            yield return new("k" + i.ToString(CultureInfo.InvariantCulture), i == hitAt ? Secret : "x");
    }

    /// <summary>A long key is capped in the found-in line, as in the scope line.</summary>
    [Test]
    public async Task LongKey_IsCappedWhereItIsNamed(CancellationToken cancellationToken)
    {
        cancellationToken.ThrowIfCancellationRequested();
        FakeLogCollector collector = new();
        FakeLogger logger = new(collector, "Keys");
        var key = new string('k', 3_000);
        using (logger.BeginScope(new Dictionary<string, object?>(StringComparer.Ordinal) { [key] = Secret }))
            logger.Log(LogLevel.Information, default, "m", null, static (state, _) => state);

        await Assert.That(string.Join(", ", RecordText.Locate(collector.LatestRecord, Secret, StringComparison.Ordinal)))
            .IsEqualTo("scope value " + new string('k', 2_000) + "... (1000 more characters)");
    }

    /// <summary>A scope of pairs that can be read only once: each read takes what is left.</summary>
    private sealed class OneShot : IEnumerable<KeyValuePair<string, object?>>
    {
        /// <summary>The pairs not read yet.</summary>
        private readonly Queue<KeyValuePair<string, object?>> _left = new([new("Token", Secret)]);

        /// <inheritdoc/>
        public IEnumerator<KeyValuePair<string, object?>> GetEnumerator()
        {
            while (_left.TryDequeue(out var pair))
                yield return pair;
        }

        /// <inheritdoc/>
        IEnumerator IEnumerable.GetEnumerator() => GetEnumerator();
    }

    /// <summary>A scope that implements only the scope contract, not a collection interface.</summary>
    private sealed class ContractOnly : IEnumerable<KeyValuePair<string, object?>>
    {
        /// <inheritdoc/>
        public IEnumerator<KeyValuePair<string, object?>> GetEnumerator()
        {
            yield return new("Token", Secret);
        }

        /// <inheritdoc/>
        IEnumerator IEnumerable.GetEnumerator() => GetEnumerator();
    }
}
