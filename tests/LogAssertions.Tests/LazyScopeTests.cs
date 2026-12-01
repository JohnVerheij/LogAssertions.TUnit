using System;
using System.Collections;
using System.Collections.Concurrent;
using System.Collections.Generic;
using System.Globalization;
using System.IO;
using System.Linq;
using System.Threading;
using System.Threading.Tasks;
using LogAssertions;
using Microsoft.Extensions.Logging;
using Microsoft.Extensions.Logging.Testing;

namespace LogAssertions.Tests;

/// <summary>
/// Pins what is enumerated when a scope is searched or rendered (v0.18.0): only materialized collections. A lazy query, a
/// generator, a one-shot or consuming sequence, or one that throws, is read by its own text and never enumerated; a
/// collection changed while it is read falls back to its text; a scope line writes at most 20 elements per collection.
/// </summary>
[Timeout(30_000)]
internal sealed class LazyScopeTests
{
    /// <summary>The substring the tests look for.</summary>
    private const string Secret = "S3cr3t";

    /// <summary>Logs a record inside <paramref name="scope"/> and returns the collector.</summary>
    /// <param name="scope">The scope.</param>
    /// <returns>The collector.</returns>
    private static FakeLogCollector InScope(object scope)
    {
        FakeLogCollector collector = new();
        FakeLogger logger = new(collector, "Category");
        using (logger.BeginScope(scope))
            logger.Log(LogLevel.Information, new EventId(1), "nothing here", null, static (state, _) => state);
        return collector;
    }

    /// <summary>Searches and dumps the record logged inside <paramref name="scope"/>, and returns whether the search found
    /// <paramref name="substring"/> and the dump's scope line.</summary>
    /// <param name="scope">The scope.</param>
    /// <param name="substring">The substring.</param>
    /// <returns>Whether it was found, and the scope line.</returns>
    private static (bool Found, string Line) SearchAndDump(object scope, string substring = Secret)
    {
        var collector = InScope(scope);
        var found = LogFilter.ContainingAnywhere(substring, StringComparison.Ordinal).Matches(collector.LatestRecord);
        using StringWriter writer = new(CultureInfo.InvariantCulture);
        collector.DumpTo(writer);
        var line = writer.ToString().Split(Environment.NewLine)
            .Where(static text => text.StartsWith("    scope: ", StringComparison.Ordinal))
            .Select(static text => text["    scope: ".Length..])
            .FirstOrDefault() ?? string.Empty;
        return (found, line);
    }

    /// <summary>An endless generator, a lazy Select and a consuming enumerable are not enumerated: the search and the dump
    /// end, nothing runs, nothing is taken.</summary>
    [Test]
    public async Task LazySequences_AreNotEnumerated(CancellationToken cancellationToken)
    {
        cancellationToken.ThrowIfCancellationRequested();
        var steps = 0;
        IEnumerable<string> Endless()
        {
            // Two billion items: endless for any reader that tried.
            for (var i = 0; i < int.MaxValue; i++)
            {
                steps++;
                yield return Secret;
            }
        }

        var selected = 0;
        var lazy = Enumerable.Range(0, 3).Select(i =>
        {
            selected++;
            return Secret + i.ToString(CultureInfo.InvariantCulture);
        });
        using BlockingCollection<string> queue = [Secret, "b"];

        var endless = SearchAndDump(Endless());
        var select = SearchAndDump(lazy);
        var consuming = SearchAndDump(queue.GetConsumingEnumerable(CancellationToken.None));

        await Assert.That(endless.Found).IsFalse();
        await Assert.That(select.Found).IsFalse();
        await Assert.That(consuming.Found).IsFalse();
        await Assert.That(steps).IsEqualTo(0);
        await Assert.That(selected).IsEqualTo(0);
        await Assert.That(queue.Count).IsEqualTo(2);
        await Assert.That(consuming.Line).DoesNotContain(Secret, StringComparison.Ordinal);
    }

    /// <summary>A sequence that throws when enumerated, or that can be enumerated once, is left alone: the search and the
    /// dump work, and the one-shot sequence still gives its items afterwards.</summary>
    [Test]
    public async Task ThrowingAndOneShotSequences_AreLeftAlone(CancellationToken cancellationToken)
    {
        cancellationToken.ThrowIfCancellationRequested();
        var oneShot = new OneShot();

        var throwing = SearchAndDump(new Throwing());
        var once = SearchAndDump(oneShot);

        await Assert.That(throwing.Found).IsFalse();
        await Assert.That(throwing.Line).IsEqualTo(typeof(Throwing).ToString());
        await Assert.That(once.Found).IsFalse();
        await Assert.That(oneShot.Cast<string>().ToList()).IsEquivalentTo([Secret]);
    }

    /// <summary>A collection whose enumeration throws <see cref="InvalidOperationException"/>, as one changed by another
    /// thread while it is read does, is read by its own text: no exception, and the text is searched and shown.</summary>
    [Test]
    public async Task ChangedCollection_FallsBackToItsText(CancellationToken cancellationToken)
    {
        cancellationToken.ThrowIfCancellationRequested();

        var scope = SearchAndDump(new Changing());
        var value = SearchAndDump(new Dictionary<string, object>(StringComparer.Ordinal) { ["v"] = new Changing() });
        var pairs = SearchAndDump(new ChangingPairs());

        await Assert.That(scope.Found).IsTrue();
        await Assert.That(scope.Line).IsEqualTo("changing " + Secret);
        await Assert.That(value.Found).IsTrue();
        await Assert.That(value.Line).IsEqualTo("v=changing " + Secret);
        await Assert.That(pairs.Found).IsTrue();
        await Assert.That(pairs.Line).IsEqualTo("changing pairs " + Secret);
    }

    /// <summary>A scope line writes at most 20 elements of a collection, then how many more there are; the search reads
    /// them all; a large array keeps the dump small.</summary>
    [Test]
    public async Task ScopeLine_CapsEachCollection(CancellationToken cancellationToken)
    {
        cancellationToken.ThrowIfCancellationRequested();
        var numbers = Enumerable.Range(0, 25).ToArray();
        var pairs = Enumerable.Range(0, 25).ToDictionary(static i => "k" + i.ToString(CultureInfo.InvariantCulture), static i => (object)i, StringComparer.Ordinal);
        HashSet<string> set = new(StringComparer.Ordinal) { Secret };
        var large = new int[1_000_000];
        large[^1] = 7;

        var array = SearchAndDump(numbers, "24");
        var dictionary = SearchAndDump(pairs, "24");
        var nested = SearchAndDump(new Dictionary<string, object>(StringComparer.Ordinal) { ["n"] = numbers });
        var hashSet = SearchAndDump(set);
        var big = SearchAndDump(large, "7");

        await Assert.That(array.Found).IsTrue();
        await Assert.That(array.Line).IsEqualTo(
            "[0, 1, 2, 3, 4, 5, 6, 7, 8, 9, 10, 11, 12, 13, 14, 15, 16, 17, 18, 19, ... (5 more)]");
        await Assert.That(dictionary.Found).IsTrue();
        await Assert.That(dictionary.Line).EndsWith("k18=18, k19=19, ... (5 more)", StringComparison.Ordinal);
        await Assert.That(nested.Line).IsEqualTo(
            "n=[0, 1, 2, 3, 4, 5, 6, 7, 8, 9, 10, 11, 12, 13, 14, 15, 16, 17, 18, 19, ... (5 more)]");
        await Assert.That(hashSet.Found).IsTrue();
        await Assert.That(hashSet.Line).IsEqualTo("[" + Secret + "]");
        await Assert.That(big.Found).IsTrue();
        await Assert.That(big.Line.Length).IsLessThan(200);
    }

    /// <summary>A sequence whose enumeration throws.</summary>
    private sealed class Throwing : IEnumerable
    {
        /// <inheritdoc/>
        public IEnumerator GetEnumerator() => throw new ObjectDisposedException(nameof(Throwing));
    }

    /// <summary>A sequence that can be enumerated once.</summary>
    private sealed class OneShot : IEnumerable
    {
        /// <summary>Whether the sequence has been enumerated.</summary>
        private bool _used;

        /// <inheritdoc/>
        public IEnumerator GetEnumerator()
        {
            if (_used)
                throw new InvalidOperationException("The sequence can be enumerated once.");
            _used = true;
            return new[] { Secret }.GetEnumerator();
        }
    }

    /// <summary>A materialized collection whose enumeration fails as a collection changed by another thread does.</summary>
    private sealed class Changing : ICollection
    {
        /// <inheritdoc/>
        public int Count => 1;

        /// <inheritdoc/>
        public bool IsSynchronized => false;

        /// <inheritdoc/>
        public object SyncRoot => this;

        /// <inheritdoc/>
        public void CopyTo(Array array, int index) => throw new NotSupportedException();

        /// <inheritdoc/>
        public IEnumerator GetEnumerator() => throw new InvalidOperationException("Collection was modified; enumeration operation may not execute.");

        /// <inheritdoc/>
        public override string ToString() => "changing " + Secret;
    }

    /// <summary>A materialized key/value collection whose enumeration fails as a collection changed by another thread
    /// does.</summary>
    private sealed class ChangingPairs : IReadOnlyCollection<KeyValuePair<string, object?>>
    {
        /// <inheritdoc/>
        public int Count => 1;

        /// <inheritdoc/>
        public IEnumerator<KeyValuePair<string, object?>> GetEnumerator() => throw new InvalidOperationException("Collection was modified.");

        /// <inheritdoc/>
        IEnumerator IEnumerable.GetEnumerator() => GetEnumerator();

        /// <inheritdoc/>
        public override string ToString() => "changing pairs " + Secret;
    }
}
