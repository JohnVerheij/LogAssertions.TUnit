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

    /// <summary>A scope from a message template without placeholders: no pairs but the template, and its own text.</summary>
    private static readonly Func<ILogger, IDisposable?> PlainScope = LoggerMessage.DefineScope("tenant acme");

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

    /// <summary>A scope of pairs that is not materialized and holds no hit is read up to 1,000,000 pairs: one that ends
    /// there is decided, and one that goes on throws instead of reading on (it could be endless), so a hit past the limit
    /// never reads as absent.</summary>
    [Test]
    public async Task UnmaterializedPairs_AreReadUpToTheLimit(CancellationToken cancellationToken)
    {
        cancellationToken.ThrowIfCancellationRequested();
        var filter = LogFilter.ContainingAnywhere(Secret, StringComparison.Ordinal);

        await Assert.That(filter.Matches(InScope(Lazy(ValueShapes.LazyPairLimit, hitAt: -1)))).IsFalse();
        await Assert.That(filter.Matches(InScope(Lazy(ValueShapes.LazyPairLimit, hitAt: ValueShapes.LazyPairLimit - 1)))).IsTrue();
        await Assert.That(() => filter.Matches(InScope(Endless(hitAt: ValueShapes.LazyPairLimit)))).Throws<InvalidOperationException>();

        var unended = await Assert.That(() => filter.Matches(InScope(Endless(hitAt: -1)))).Throws<InvalidOperationException>();
        await Assert.That(unended!.Message).StartsWith(
            "ContainingAnywhere found no \"S3cr3t\" in the first 1,000,000 pairs of a scope that is not materialized (",
            StringComparison.Ordinal);
        await Assert.That(unended.Message).EndsWith(
            "), and the scope did not end there, so it cannot tell whether the rest holds it: such a scope can be endless. "
            + "Log the scope as a materialized collection, such as a Dictionary<string, object?> or a list of pairs.",
            StringComparison.Ordinal);
    }

    /// <summary>A scope not read to its end leaves the verdict to the rest of the record: a hit in a later scope or in the
    /// exception decides it, and the found-in line notes the scope; without a hit there is no found-in line.</summary>
    [Test]
    public async Task UnendedScope_LeavesTheVerdictToTheRestOfTheRecord(CancellationToken cancellationToken)
    {
        cancellationToken.ThrowIfCancellationRequested();
        FakeLogCollector collector = new();
        FakeLogger logger = new(collector, "Pairs");
        using (logger.BeginScope(Endless(hitAt: -1)))
        {
            using (logger.BeginScope(new Dictionary<string, object?>(StringComparer.Ordinal) { ["Token"] = Secret }))
                logger.Log(LogLevel.Information, default, "m", null, static (state, _) => state);
            logger.Log(LogLevel.Error, default, "m", new FormatException(Secret), static (state, _) => state);
            logger.Log(LogLevel.Error, default, Secret, new FormatException(Secret), static (state, _) => state);
        }

        var records = collector.GetSnapshot();

        await Assert.That(RecordText.Contains(records[0], Secret, StringComparison.Ordinal)).IsTrue();
        await Assert.That(RecordText.Contains(records[1], Secret, StringComparison.Ordinal)).IsTrue();
        await Assert.That(string.Join(", ", RecordText.Locate(records[2], Secret, StringComparison.Ordinal)))
            .IsEqualTo("message, exception FormatException, ... (a scope that is not materialized was read up to 1,000,000 pairs)");
        await Assert.That(RecordText.Locate(InScope(Endless(hitAt: -1)), Secret, StringComparison.Ordinal)).IsEmpty();
    }

    /// <summary><see cref="LogFilter.WithScopeProperty(string)"/> reads a scope that is not materialized up to the same
    /// limit: a match decides, also in a later scope, a materialized scope is read in full, and a scope that goes on
    /// without a match throws instead of reading on.</summary>
    [Test]
    public async Task ScopeProperty_ReadsAnUnmaterializedScopeUpToTheLimit(CancellationToken cancellationToken)
    {
        cancellationToken.ThrowIfCancellationRequested();
        List<KeyValuePair<string, object?>> materialized = [.. Lazy(ValueShapes.LazyPairLimit + 1, hitAt: -1)];
        FakeLogCollector collector = new();
        FakeLogger logger = new(collector, "Pairs");
        using (logger.BeginScope(Endless(hitAt: -1)))
        using (logger.BeginScope(new Dictionary<string, object?>(StringComparer.Ordinal) { ["Tenant"] = "acme" }))
            logger.Log(LogLevel.Information, default, "m", null, static (state, _) => state);

        await Assert.That(LogFilter.WithScopeProperty("k3", "x").Matches(InScope(Endless(hitAt: -1)))).IsTrue();
        await Assert.That(LogFilter.WithScopeProperty("Tenant", "acme").Matches(collector.LatestRecord)).IsTrue();
        await Assert.That(LogFilter.WithScopeProperty("Tenant").Matches(InScope(materialized))).IsFalse();

        var unended = await Assert.That(() => LogFilter.WithScopeProperty("Tenant").Matches(InScope(Endless(hitAt: -1))))
            .Throws<InvalidOperationException>();
        await Assert.That(unended!.Message).StartsWith(
            "WithScopeProperty found no matching pair with the key \"Tenant\" in the first 1,000,000 pairs of a scope that is not materialized (",
            StringComparison.Ordinal);
        await Assert.That(unended.Message).Contains("so it cannot tell whether the rest holds one: ", StringComparison.Ordinal);
    }

    /// <summary>The snapshot renderer writes a scope that is not materialized in full when it ends within the limit, and
    /// throws when it goes on, instead of growing its text without end.</summary>
    [Test]
    public async Task SnapshotRenderer_StopsAtAnUnendedScope(CancellationToken cancellationToken)
    {
        cancellationToken.ThrowIfCancellationRequested();
        FakeLogCollector finite = new();
        FakeLogger finiteLogger = new(finite, "Pairs");
        using (finiteLogger.BeginScope(Lazy(3, hitAt: -1)))
            finiteLogger.Log(LogLevel.Information, default, "m", null, static (state, _) => state);
        FakeLogCollector endless = new();
        FakeLogger endlessLogger = new(endless, "Pairs");
        using (endlessLogger.BeginScope(Endless(hitAt: -1)))
            endlessLogger.Log(LogLevel.Information, default, "m", null, static (state, _) => state);

        await Assert.That(LogSnapshotRenderer.Render(finite)).Contains("scope: k0=x, k1=x, k2=x", StringComparison.Ordinal);

        var unended = await Assert.That(() => LogSnapshotRenderer.Render(endless)).Throws<InvalidOperationException>();
        await Assert.That(unended!.Message).StartsWith(
            "LogSnapshotRenderer wrote the first 1,000,000 pairs of a scope that is not materialized (",
            StringComparison.Ordinal);
        await Assert.That(unended.Message).Contains("so it cannot write the scope in full: ", StringComparison.Ordinal);
    }

    /// <summary>The limit counts every pair of the source, the template pairs that are left out included: an endless tail
    /// of <c>{OriginalFormat}</c> pairs ends the search with the throw and the scope line of a dump with
    /// <c>... (more)</c>, instead of waiting for a pair that never comes.</summary>
    [Test]
    public async Task TemplateTail_CountsTowardTheLimit(CancellationToken cancellationToken)
    {
        cancellationToken.ThrowIfCancellationRequested();
        FakeLogCollector collector = new();
        FakeLogger logger = new(collector, "Pairs");
        using (logger.BeginScope(TemplateTail()))
            logger.Log(LogLevel.Information, default, "m", null, static (state, _) => state);

        await Assert.That(() => RecordText.Contains(collector.LatestRecord, Secret, StringComparison.Ordinal)).Throws<InvalidOperationException>();
        await Assert.That(Dump(collector).Split(Environment.NewLine)).Contains("    scope: Token=x, ... (more)");

        FakeLogCollector empties = new();
        FakeLogger emptyLogger = new(empties, "Pairs");
        using (emptyLogger.BeginScope(new Dictionary<string, object?>(StringComparer.Ordinal)))
        using (emptyLogger.BeginScope(Lazy(3, hitAt: -1).Where(static _ => false)))
            emptyLogger.Log(LogLevel.Information, default, "m", null, static (state, _) => state);
        using (emptyLogger.BeginScope(TemplateTailOnly()))
            emptyLogger.Log(LogLevel.Information, default, "m", null, static (state, _) => state);
        var lines = Dump(empties).Split(Environment.NewLine);
        await Assert.That(lines).Contains("    scope: {} | {}");
        await Assert.That(lines).Contains("    scope: ... (more)");

        FakeLogCollector plain = new();
        FakeLogger plainLogger = new(plain, "Pairs");
        using (PlainScope(plainLogger))
            plainLogger.Log(LogLevel.Information, default, "m", null, static (state, _) => state);
        await Assert.That(Dump(plain).Split(Environment.NewLine)).Contains("    scope: tenant acme");
    }

    /// <summary>The other readers decide a scope of exactly 1,000,000 pairs and throw past it: every
    /// <c>WithScopeProperty</c> overload, and the snapshot renderer.</summary>
    [Test]
    public async Task OtherReaders_DecideAScopeOfExactlyTheLimit(CancellationToken cancellationToken)
    {
        cancellationToken.ThrowIfCancellationRequested();
        FakeLogCollector collector = new();
        FakeLogger logger = new(collector, "Pairs");
        using (logger.BeginScope(Lazy(ValueShapes.LazyPairLimit, hitAt: -1)))
            logger.Log(LogLevel.Information, default, "m", null, static (state, _) => state);
        var endless = InScope(Endless(hitAt: -1));

        await Assert.That(LogFilter.WithScopeProperty("Tenant").Matches(collector.LatestRecord)).IsFalse();
        await Assert.That(LogSnapshotRenderer.Render(collector)).Contains("k999999=x", StringComparison.Ordinal);
        await Assert.That(() => LogFilter.WithScopeProperty("Tenant", "acme").Matches(endless)).Throws<InvalidOperationException>();
        await Assert.That(() => LogFilter.WithScopeProperty("Tenant", static _ => true).Matches(endless)).Throws<InvalidOperationException>();
        await Assert.That(() => LogFilter.WithScopeProperty<int>("Tenant", 1).Matches(endless)).Throws<InvalidOperationException>();
        await Assert.That(() => LogFilter.WithScopeProperty<int>("Tenant", static _ => true).Matches(endless)).Throws<InvalidOperationException>();
        await Assert.That(() => LogFilter.WithScopeProperties(new Dictionary<string, object?>(StringComparer.Ordinal) { ["Tenant"] = "acme" }).Matches(endless))
            .Throws<InvalidOperationException>();
    }

    /// <summary>Only a scope of pairs that is not materialized is bounded: one that is a materialized collection without
    /// being a collection of pairs is read as before, and the bounded pairs read the same through the non-generic
    /// interface.</summary>
    [Test]
    public async Task PairScopes_AreBoundedOnlyWhenNotMaterialized(CancellationToken cancellationToken)
    {
        cancellationToken.ThrowIfCancellationRequested();
        var lazy = ValueShapes.PairSequence(Lazy(2, hitAt: 1), scope: true);
        var read = 0;
        foreach (var pair in (IEnumerable)lazy!)
            read += pair is KeyValuePair<string, object?> ? 1 : 0;

        await Assert.That(lazy).IsTypeOf<ValueShapes.BoundedPairs>();
        await Assert.That(read).IsEqualTo(2);
        await Assert.That(ValueShapes.PairSequence(new CollectionPairs(), scope: true)).IsNotTypeOf<ValueShapes.BoundedPairs>();
        await Assert.That(string.Join(", ", RecordText.Locate(InScope(new CollectionPairs()), Secret, StringComparison.Ordinal)))
            .IsEqualTo("scope value Token");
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
    /// <param name="hitAt">The index of the pair that holds the secret, or -1 for none.</param>
    /// <returns>The pairs.</returns>
    private static IEnumerable<KeyValuePair<string, object?>> Endless(int hitAt) => Lazy(int.MaxValue, hitAt);

    /// <summary>Returns <c>{OriginalFormat}</c> pairs without end, and no other pair.</summary>
    /// <returns>The pairs.</returns>
    private static IEnumerable<KeyValuePair<string, object?>> TemplateTailOnly()
    {
        for (var i = 0; i < int.MaxValue; i++)
            yield return new("{OriginalFormat}", "m");
    }

    /// <summary>Returns the pair <c>Token=x</c>, then <c>{OriginalFormat}</c> pairs without end.</summary>
    /// <returns>The pairs.</returns>
    private static IEnumerable<KeyValuePair<string, object?>> TemplateTail()
    {
        yield return new("Token", "x");
        for (var i = 0; i < int.MaxValue; i++)
            yield return new("{OriginalFormat}", "m");
    }

    /// <summary>Returns <paramref name="count"/> pairs, not materialized, <see cref="Secret"/> as the value of pair
    /// <paramref name="hitAt"/> and <c>x</c> as every other value.</summary>
    /// <param name="count">The number of pairs.</param>
    /// <param name="hitAt">The index of the pair that holds the secret, or -1 for none.</param>
    /// <returns>The pairs.</returns>
    private static IEnumerable<KeyValuePair<string, object?>> Lazy(int count, int hitAt)
    {
        for (var i = 0; i < count; i++)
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

    /// <summary>A scope of pairs that is a materialized collection (a non-generic <see cref="ICollection"/>) without being
    /// a collection of pairs.</summary>
    private sealed class CollectionPairs : ICollection, IEnumerable<KeyValuePair<string, object?>>
    {
        /// <summary>The pairs.</summary>
        private readonly KeyValuePair<string, object?>[] _pairs = [new("Token", Secret)];

        /// <inheritdoc/>
        public int Count => _pairs.Length;

        /// <inheritdoc/>
        public bool IsSynchronized => false;

        /// <inheritdoc/>
        public object SyncRoot => _pairs;

        /// <inheritdoc/>
        public void CopyTo(Array array, int index) => _pairs.CopyTo(array, index);

        /// <inheritdoc/>
        public IEnumerator<KeyValuePair<string, object?>> GetEnumerator() => ((IEnumerable<KeyValuePair<string, object?>>)_pairs).GetEnumerator();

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
