using System;
using System.Collections;
using System.Collections.Generic;
using System.Collections.Immutable;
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
/// Pins how scopes and values are read (v0.18.0), the same for <see cref="LogFilter.ContainingAnywhere"/> and the scope
/// line of a dump or failure: dictionaries of any value type by their values (keys not searched), tuples by their items in
/// the invariant culture, collections item by item, a value's own text unless it is only its type name, and a shared
/// collection once per path.
/// </summary>
[Timeout(10_000)]
[NotInParallel(nameof(CultureInfo))]
internal sealed class ScopeShapeTests
{
    /// <summary>The substring the tests look for.</summary>
    private const string Secret = "S3cr3t";

    /// <summary>A scope of two texts.</summary>
    private static readonly string[] TwoTexts = ["a", "b"];

    /// <summary>A value of one text.</summary>
    private static readonly string[] OneText = ["a"];

    /// <summary>Logs a record with no properties inside <paramref name="scope"/> and returns it.</summary>
    /// <param name="scope">The scope.</param>
    /// <returns>The record.</returns>
    private static FakeLogRecord InScope(object scope)
    {
        FakeLogCollector collector = new();
        FakeLogger logger = new(collector, "Category");
        using (logger.BeginScope(scope))
            logger.Log(LogLevel.Information, new EventId(1), "nothing here", null, static (state, _) => state);
        return collector.LatestRecord;
    }

    /// <summary>Returns whether the record logged inside <paramref name="scope"/> carries <paramref name="substring"/>
    /// anywhere.</summary>
    /// <param name="scope">The scope.</param>
    /// <param name="substring">The substring.</param>
    /// <returns>Whether the filter matched.</returns>
    private static bool Finds(object scope, string substring = Secret)
        => LogFilter.ContainingAnywhere(substring, StringComparison.Ordinal).Matches(InScope(scope));

    /// <summary>Returns the scope line a dump writes for <paramref name="scope"/>.</summary>
    /// <param name="scope">The scope.</param>
    /// <returns>The line, without its indentation.</returns>
    private static string ScopeLine(object scope)
    {
        FakeLogCollector collector = new();
        FakeLogger logger = new(collector, "Category");
        using (logger.BeginScope(scope))
            logger.Log(LogLevel.Information, new EventId(1), "m", null, static (state, _) => state);
        using StringWriter writer = new(CultureInfo.InvariantCulture);
        collector.DumpTo(writer);
        return writer.ToString().Split(Environment.NewLine)
            .Where(static line => line.StartsWith("    scope: ", StringComparison.Ordinal))
            .Select(static line => line["    scope: ".Length..])
            .FirstOrDefault() ?? string.Empty;
    }

    /// <summary>Dictionaries of any value type are read by their values, through <see cref="DictionaryEntry"/>; a tuple by
    /// its items; their keys are not searched.</summary>
    [Test]
    public async Task DictionariesAndTuples_AreReadByTheirValues(CancellationToken cancellationToken)
    {
        cancellationToken.ThrowIfCancellationRequested();

        await Assert.That(Finds(new Dictionary<string, string[]>(StringComparer.Ordinal) { ["t"] = [Secret] })).IsTrue();
        await Assert.That(Finds(new Dictionary<string, List<string>>(StringComparer.Ordinal) { ["t"] = [Secret] })).IsTrue();
        await Assert.That(Finds(new Dictionary<int, string> { [1] = Secret })).IsTrue();
        await Assert.That(Finds(new Hashtable { ["t"] = Secret })).IsTrue();
        await Assert.That(Finds(("a", Secret))).IsTrue();
        await Assert.That(Finds(new Dictionary<string, object>(StringComparer.Ordinal) { ["t"] = Tuple.Create(1, Secret) })).IsTrue();
        await Assert.That(Finds(new Dictionary<string, int>(StringComparer.Ordinal) { [Secret] = 1 })).IsFalse();
        await Assert.That(Finds(new Dictionary<string, Guid>(StringComparer.Ordinal) { [Secret] = Guid.Empty })).IsFalse();
        await Assert.That(Finds(new Dictionary<string, object>(StringComparer.Ordinal) { [Secret] = 1 })).IsFalse();
    }

    /// <summary>Values, tuple items and dictionary values are read in their invariant-culture text, whatever the current
    /// culture; a tuple's own text (which the current culture writes) is not searched.</summary>
    [Test]
    public async Task ValuesAndTupleItems_UseTheInvariantCulture(CancellationToken cancellationToken)
    {
        cancellationToken.ThrowIfCancellationRequested();
        var previous = CultureInfo.CurrentCulture;
        CultureInfo.CurrentCulture = new CultureInfo("nl-NL");
        try
        {
            await Assert.That(Finds(new Dictionary<string, decimal>(StringComparer.Ordinal) { ["amount"] = 1234.5m }, "1234.5")).IsTrue();
            await Assert.That(Finds(("a", 1234.5m), "1234.5")).IsTrue();
            await Assert.That(Finds(("a", 1234.5m), "1234,5")).IsFalse();
            await Assert.That(ScopeLine(("a", 1234.5m))).IsEqualTo("(a, 1234.5)");
            await Assert.That(ScopeLine(new Dictionary<string, object>(StringComparer.Ordinal) { ["amount"] = 1234.5m })).IsEqualTo("amount=1234.5");
        }
        finally
        {
            CultureInfo.CurrentCulture = previous;
        }
    }

    /// <summary>A value is searched in its own text unless that is only its type name, also a collection whose items do
    /// not hold the substring.</summary>
    [Test]
    public async Task OwnText_IsSearchedUnlessItIsTheTypeName(CancellationToken cancellationToken)
    {
        cancellationToken.ThrowIfCancellationRequested();

        await Assert.That(Finds(new Dictionary<string, object>(StringComparer.Ordinal) { ["a"] = new object() }, "Object")).IsFalse();
        await Assert.That(Finds(new Dictionary<string, object>(StringComparer.Ordinal) { ["a"] = new Plain() }, nameof(Plain))).IsFalse();
        await Assert.That(Finds(new Dictionary<string, object>(StringComparer.Ordinal) { ["t"] = new Tagged() })).IsTrue();
        await Assert.That(Finds(new Tagged())).IsTrue();
    }

    /// <summary>One collection under two keys is searched under both, so a failure names both; a collection that holds
    /// itself still ends its own path.</summary>
    [Test]
    public async Task SharedCollection_IsSearchedOncePerPath(CancellationToken cancellationToken)
    {
        cancellationToken.ThrowIfCancellationRequested();
        string[] shared = [Secret];
        List<object> cyclic = ["a"];
        cyclic.Add(cyclic);
        cyclic.Add(Secret);

        var record = InScope(new Dictionary<string, object>(StringComparer.Ordinal) { ["a"] = shared, ["b"] = shared });

        await Assert.That(string.Join(", ", RecordText.Locate(record, Secret, StringComparison.Ordinal))).IsEqualTo("scope value a, scope value b");
        await Assert.That(Finds(new Dictionary<string, object>(StringComparer.Ordinal) { ["c"] = cyclic })).IsTrue();
    }

    /// <summary>The scope line of a dump shows what the search reads: collections as <c>[a, b]</c>, pairs as
    /// <c>Key=value</c>, nested pairs as <c>{Key=value}</c>, tuples as <c>(a, b)</c>, a cycle and the level past the depth
    /// as <c>...</c>, and other shapes by their text.</summary>
    [Test]
    public async Task ScopeLine_ShowsTheSearchedShape(CancellationToken cancellationToken)
    {
        cancellationToken.ThrowIfCancellationRequested();
        List<object> cyclic = ["a"];
        cyclic.Add(cyclic);

        await Assert.That(ScopeLine(new Dictionary<string, string[]>(StringComparer.Ordinal) { ["t"] = ["a", "b"] })).IsEqualTo("t=[a, b]");
        await Assert.That(ScopeLine(new List<KeyValuePair<string, string>> { new("Token", "x") })).IsEqualTo("Token=x");
        await Assert.That(ScopeLine(TwoTexts)).IsEqualTo("[a, b]");
        await Assert.That(ScopeLine(new Dictionary<string, object?>(StringComparer.Ordinal) { ["n"] = null, ["d"] = new Dictionary<string, int>(StringComparer.Ordinal) { ["i"] = 1 } }))
            .IsEqualTo("n=null, d={i=1}");
        await Assert.That(ScopeLine(new Dictionary<string, object>(StringComparer.Ordinal) { ["c"] = cyclic })).IsEqualTo("c=[a, ...]");
        await Assert.That(ScopeLine(new Dictionary<string, object>(StringComparer.Ordinal) { ["t"] = new object[] { new object[] { new object[] { new object[] { "deep" } } } } }))
            .IsEqualTo("t=[[[...]]]");
        await Assert.That(ScopeLine(new List<KeyValuePair<string, int>> { new("k", 1) })).IsEqualTo("[[k, 1]]");
        await Assert.That(ScopeLine(new Tagged())).IsEqualTo("tagged " + Secret);
        await Assert.That(ScopeLine(new Plain())).IsEqualTo(typeof(Plain).ToString());
    }

    /// <summary>The snapshot renderer, a contract for baselines, keeps writing scopes as before.</summary>
    [Test]
    public async Task SnapshotRenderer_IsUnchanged(CancellationToken cancellationToken)
    {
        cancellationToken.ThrowIfCancellationRequested();
        FakeLogCollector collector = new();
        FakeLogger logger = new(collector, "Category");
        using (logger.BeginScope(new Dictionary<string, object>(StringComparer.Ordinal) { ["t"] = OneText }))
            logger.Log(LogLevel.Information, new EventId(1), "m", null, static (state, _) => state);

        await Assert.That(LogSnapshotRenderer.Render(collector)).Contains("System.String[]", StringComparison.Ordinal);
    }

    /// <summary>A key/value shape inside a collection or inside a dictionary is read by its values, its keys not
    /// searched, and the hit is named by the outer key.</summary>
    [Test]
    public async Task NestedPairShapes_AreReadByTheirValues(CancellationToken cancellationToken)
    {
        cancellationToken.ThrowIfCancellationRequested();
        object[] inCollection = [new Dictionary<string, string>(StringComparer.Ordinal) { ["k"] = Secret }];
        var inDictionary = new Dictionary<string, object?>(StringComparer.Ordinal)
        {
            ["outer"] = new Dictionary<string, object?>(StringComparer.Ordinal) { ["inner"] = Secret },
        };
        object[] keyOnly = [new Dictionary<string, string>(StringComparer.Ordinal) { [Secret] = "x" }];

        await Assert.That(Finds(inCollection)).IsTrue();
        await Assert.That(Finds(inDictionary)).IsTrue();
        await Assert.That(Finds(keyOnly)).IsFalse();
        await Assert.That(string.Join(", ", RecordText.Locate(InScope(inDictionary), Secret, StringComparison.Ordinal))).IsEqualTo("scope value outer");
    }

    /// <summary>The key <c>{OriginalFormat}</c> names a message template in every key/value shape: it is neither searched
    /// nor written, whatever the value type of the dictionary.</summary>
    [Test]
    public async Task TemplateKey_IsLeftOutOfEveryPairShape(CancellationToken cancellationToken)
    {
        cancellationToken.ThrowIfCancellationRequested();
        var strings = new Dictionary<string, string>(StringComparer.Ordinal) { ["{OriginalFormat}"] = Secret, ["a"] = "x" };
        var arrays = new Dictionary<string, string[]>(StringComparer.Ordinal) { ["{OriginalFormat}"] = [Secret], ["a"] = ["x"] };
        var objects = new Dictionary<string, object?>(StringComparer.Ordinal) { ["{OriginalFormat}"] = Secret, ["a"] = "x" };

        foreach (var scope in new object[] { strings, arrays, objects })
        {
            await Assert.That(Finds(scope)).IsFalse();
            await Assert.That(ScopeLine(scope)).DoesNotContain("{OriginalFormat}", StringComparison.Ordinal);
        }

        await Assert.That(ScopeLine(strings)).IsEqualTo("a=x");
        await Assert.That(ScopeLine(arrays)).IsEqualTo("a=[x]");
    }

    /// <summary>A value whose formatted text is <see langword="null"/> reads as empty, as a scope and as a value in one, in
    /// the search and in the scope line, instead of throwing.</summary>
    [Test]
    public async Task NullFormattedText_ReadsAsEmpty(CancellationToken cancellationToken)
    {
        cancellationToken.ThrowIfCancellationRequested();
        var inside = new Dictionary<string, object?>(StringComparer.Ordinal) { ["v"] = new NullText() };

        await Assert.That(Finds(new NullText())).IsFalse();
        await Assert.That(ScopeLine(new NullText())).IsEqualTo(string.Empty);
        await Assert.That(Finds(inside)).IsFalse();
        await Assert.That(ScopeLine(inside)).IsEqualTo("v=");
    }

    /// <summary>A default <c>ImmutableArray&lt;T&gt;</c>, which throws already when its count is read, is read by its own
    /// text as a scope, as a value in one, and as a scope of pairs, in the search and in the scope line, instead of
    /// throwing.</summary>
    [Test]
    public async Task DefaultImmutableArray_IsReadByItsText(CancellationToken cancellationToken)
    {
        cancellationToken.ThrowIfCancellationRequested();
        const string ArrayType = "System.Collections.Immutable.ImmutableArray`1[";
        var inside = new Dictionary<string, object?>(StringComparer.Ordinal) { ["ids"] = default(ImmutableArray<string>) };

        await Assert.That(Finds(default(ImmutableArray<string>))).IsFalse();
        await Assert.That(ScopeLine(default(ImmutableArray<string>))).StartsWith(ArrayType, StringComparison.Ordinal);
        await Assert.That(Finds(inside)).IsFalse();
        await Assert.That(ScopeLine(inside)).StartsWith("ids=" + ArrayType, StringComparison.Ordinal);
        await Assert.That(Finds(default(ImmutableArray<KeyValuePair<string, object?>>))).IsFalse();
        await Assert.That(ScopeLine(default(ImmutableArray<KeyValuePair<string, object?>>))).StartsWith(ArrayType, StringComparison.Ordinal);
    }

    /// <summary>An enumerable that is not a materialized collection, so it is read by its own text, which says something
    /// its items do not.</summary>
    private sealed class Tagged : IEnumerable
    {
        /// <inheritdoc/>
        public IEnumerator GetEnumerator()
        {
            yield return "x";
        }

        /// <inheritdoc/>
        public override string ToString() => "tagged " + Secret;
    }

    /// <summary>A value whose text is only its type name.</summary>
    private sealed class Plain
    {
        /// <summary>A value the text does not show.</summary>
        public int Value { get; } = 7;
    }

    /// <summary>A value whose formatted text is <see langword="null"/>, against the contract of
    /// <see cref="IFormattable"/>.</summary>
    private sealed class NullText : IFormattable
    {
        /// <inheritdoc/>
        public string ToString(string? format, IFormatProvider? formatProvider) => null!;
    }
}
