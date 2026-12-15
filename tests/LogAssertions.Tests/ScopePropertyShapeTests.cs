using System;
using System.Collections;
using System.Collections.Concurrent;
using System.Collections.Frozen;
using System.Collections.Generic;
using System.Collections.Immutable;
using System.Collections.ObjectModel;
using System.Globalization;
using System.Linq;
using System.Threading;
using System.Threading.Tasks;
using LogAssertions;
using Microsoft.Extensions.Logging;
using Microsoft.Extensions.Logging.Testing;

namespace LogAssertions.Tests;

/// <summary>Pins the scope-shape facts behind the <see cref="LogFilter.WithScopeProperty(string)"/> notes and the
/// <see cref="FakeLogRecordScopeExtensions.GetScopeValue{T}"/> text (v0.19.0), and the C# type names they use.</summary>
[Timeout(10_000)]
internal sealed class ScopePropertyShapeTests
{
    /// <summary>Why scopes that are not pair sequences do not count.</summary>
    private const string Why = ScopePropertyShape.ExportedShape;

    /// <summary>What to log instead.</summary>
    private const string Suggest = ScopePropertyShape.SuggestMaterializedObjectPairs;

    /// <summary>A message-template scope of <c>Microsoft.Extensions.Logging</c>, without the key <c>Tenant</c>.</summary>
    private static readonly Func<ILogger, int, IDisposable?> OrderScope = LoggerMessage.DefineScope<int>("Order {OrderId}");

    /// <summary>Logs inside <paramref name="scope"/> and returns the record.</summary>
    /// <param name="scope">The scope state.</param>
    /// <returns>The record.</returns>
    private static FakeLogRecord InScope(object scope)
    {
        FakeLogCollector collector = new();
        FakeLogger logger = new(collector, "Category");
        using (logger.BeginScope(scope))
            logger.Log(LogLevel.Information, new EventId(1), "m", null, static (state, _) => state);
        return collector.LatestRecord;
    }

    /// <summary>Logs inside <paramref name="outer"/> and <paramref name="inner"/> and returns the record.</summary>
    /// <param name="outer">The outer scope state.</param>
    /// <param name="inner">The inner scope state.</param>
    /// <returns>The record.</returns>
    private static FakeLogRecord InScopes(object outer, object inner)
    {
        FakeLogCollector collector = new();
        FakeLogger logger = new(collector, "Category");
        using (logger.BeginScope(outer))
        using (logger.BeginScope(inner))
            logger.Log(LogLevel.Information, new EventId(1), "m", null, static (state, _) => state);
        return collector.LatestRecord;
    }

    /// <summary>Returns a <c>Dictionary&lt;string, string&gt;</c> holding <paramref name="keys"/>.</summary>
    /// <param name="keys">The keys, each with the value <c>v</c>.</param>
    /// <returns>The dictionary.</returns>
    private static Dictionary<string, string> Strings(params string[] keys)
    {
        Dictionary<string, string> scope = new(StringComparer.Ordinal);
        foreach (var key in keys)
            scope[key] = "v";
        return scope;
    }

    /// <summary><see cref="FakeLogRecordScopeExtensions.GetScopeValue{T}"/> names a
    /// <c>Dictionary&lt;string, string&gt;</c> scope that carries the key.</summary>
    [Test]
    public async Task GetScopeValue_WrongShapeScope_ExplainsWhyItDoesNotCount(CancellationToken cancellationToken)
    {
        cancellationToken.ThrowIfCancellationRequested();
        var record = InScope(Strings("Tenant"));

        var missing = await Assert.That(() => record.GetScopeValue<object>("Tenant")).Throws<KeyNotFoundException>();

        await Assert.That(missing!.Message).IsEqualTo(
            "No scope of the record carries the key \"Tenant\" as a KeyValuePair<string, object?> pair: a scope of type Dictionary<string, string> carries it, which GetScopeValue and WithScopeProperty do not read. "
            + Why + " " + Suggest);
    }

    /// <summary>A non-generic dictionary scope is diagnosed the same way.</summary>
    [Test]
    public async Task GetScopeValue_HashtableScope_IsDiagnosed(CancellationToken cancellationToken)
    {
        cancellationToken.ThrowIfCancellationRequested();
        var record = InScope(new Hashtable(StringComparer.Ordinal) { ["Tenant"] = "acme" });

        var missing = await Assert.That(() => record.GetScopeValue<object>("Tenant")).Throws<KeyNotFoundException>();

        await Assert.That(missing!.Message).Contains("a scope of type Hashtable carries it", StringComparison.Ordinal);
    }

    /// <summary>T17: an array of text pairs is named as C# writes it.</summary>
    [Test]
    public async Task GetScopeValue_ArrayOfStringPairs_IsNamedAsCSharpWritesIt(CancellationToken cancellationToken)
    {
        cancellationToken.ThrowIfCancellationRequested();
        var record = InScope(new[] { new KeyValuePair<string, string>("Tenant", "acme") });

        var missing = await Assert.That(() => record.GetScopeValue<string>("Tenant")).Throws<KeyNotFoundException>();

        await Assert.That(missing!.Message).Contains("a scope of type KeyValuePair<string, string>[] carries it", StringComparison.Ordinal);
    }

    /// <summary>When pair scopes carry other keys but not the one asked for, the message stays the older wording.</summary>
    [Test]
    public async Task GetScopeValue_PairScopesWithoutTheKey_ListsCarriedKeys(CancellationToken cancellationToken)
    {
        cancellationToken.ThrowIfCancellationRequested();
        var record = InScope(new Dictionary<string, object?>(StringComparer.Ordinal) { ["CycleId"] = 1 });

        var missing = await Assert.That(() => record.GetScopeValue<string>("Tenant")).Throws<KeyNotFoundException>();

        await Assert.That(missing!.Message).IsEqualTo("No scope of the record carries the key \"Tenant\"; the scopes carry: CycleId.");
    }

    /// <summary>The key is found in an unread shape wherever it is, also after the 20 entries a failure shows.</summary>
    [Test]
    public async Task GetScopeValue_KeyAfterTwentyEntriesOfAnUnreadShape_ExplainsWhyItDoesNotCount(CancellationToken cancellationToken)
    {
        cancellationToken.ThrowIfCancellationRequested();
        Dictionary<string, string> scope = new(StringComparer.Ordinal);
        for (var i = 0; i < LogAssertionRendering.ScopeItemLimit; i++)
            scope["k" + i.ToString(CultureInfo.InvariantCulture)] = "x";
        scope["Tenant"] = "acme";
        var record = InScope(scope);

        var missing = await Assert.That(() => record.GetScopeValue<object>("Tenant")).Throws<KeyNotFoundException>();

        await Assert.That(missing!.Message).Contains("a scope of type Dictionary<string, string> carries it", StringComparison.Ordinal);
    }

    /// <summary><c>GetScopeValue</c> reads a pair scope that is not materialized itself, in the same call, so after one
    /// that ended without the key it still names the unread shape.</summary>
    [Test]
    public async Task GetScopeValue_LazyPairScopeWithoutTheKey_NamesTheUnreadShape(CancellationToken cancellationToken)
    {
        cancellationToken.ThrowIfCancellationRequested();
        var record = InScopes(Lazy(3), Strings("Tenant"));

        var missing = await Assert.That(() => record.GetScopeValue<object>("Tenant")).Throws<KeyNotFoundException>();

        await Assert.That(missing!.Message).Contains("a scope of type Dictionary<string, string> carries it", StringComparison.Ordinal);
    }

    /// <summary>A key/value shape whose reading throws <see cref="InvalidOperationException"/>, as a default
    /// <c>ImmutableArray&lt;T&gt;</c> does, carries no key.</summary>
    [Test]
    public async Task GetScopeValue_DefaultImmutableArrayOfStringPairs_CarriesNoKey(CancellationToken cancellationToken)
    {
        cancellationToken.ThrowIfCancellationRequested();
        var record = InScope(default(ImmutableArray<KeyValuePair<string, string?>>));

        var missing = await Assert.That(() => record.GetScopeValue<object>("Tenant")).Throws<KeyNotFoundException>();

        await Assert.That(missing!.Message)
            .IsEqualTo("No scope of the record carries the key \"Tenant\": no scope of it is a sequence of KeyValuePair<string, object?> pairs.");
    }

    /// <summary>A key/value shape of the test's own whose enumerator throws <see cref="NotSupportedException"/> is not
    /// read for the wrong-shape text, so <c>GetScopeValue</c> keeps its own <see cref="KeyNotFoundException"/>.</summary>
    [Test]
    public async Task GetScopeValue_ScopeWhoseEnumeratorThrows_KeepsItsKeyNotFoundException(CancellationToken cancellationToken)
    {
        cancellationToken.ThrowIfCancellationRequested();
        var record = InScope(new ThrowingStringPairs());

        var missing = await Assert.That(() => record.GetScopeValue<object>("Tenant")).Throws<KeyNotFoundException>();

        await Assert.That(missing!.Message)
            .IsEqualTo("No scope of the record carries the key \"Tenant\": no scope of it is a sequence of KeyValuePair<string, object?> pairs.");
    }

    /// <summary>T21: an unread shape whose key's <c>ToString()</c> throws is searched by string keys only, so
    /// <c>GetScopeValue</c> keeps its own <see cref="KeyNotFoundException"/>, and a <c>Hashtable</c> that holds such a key
    /// and the key asked for is still named.</summary>
    [Test]
    public async Task GetScopeValue_UnreadShapeWithThrowingKeyText_KeepsItsKeyNotFoundException(CancellationToken cancellationToken)
    {
        cancellationToken.ThrowIfCancellationRequested();
        var bad = InScope(new Dictionary<BadKey, string> { [new BadKey()] = "x" });
        var mixed = InScope(new Hashtable { [new BadKey()] = "x", ["Tenant"] = "acme" });

        var missing = await Assert.That(() => bad.GetScopeValue<object>("Tenant")).Throws<KeyNotFoundException>();
        var named = await Assert.That(() => mixed.GetScopeValue<object>("Tenant")).Throws<KeyNotFoundException>();

        await Assert.That(missing!.Message)
            .IsEqualTo("No scope of the record carries the key \"Tenant\": no scope of it is a sequence of KeyValuePair<string, object?> pairs.");
        await Assert.That(named!.Message).Contains("a scope of type Hashtable carries it", StringComparison.Ordinal);
    }

    /// <summary>The note names the unread shape that carries the key; pair scopes are never read for it, whatever they
    /// are: a message-template scope, a list of pairs, one that holds the key too (with another value), an endless one, one
    /// that ends, or one whose reading throws (a default <c>ImmutableArray&lt;T&gt;</c>).</summary>
    [Test]
    public async Task UnreadShapeNote_PairScopesNeverRead_NamesTheUnreadShape(CancellationToken cancellationToken)
    {
        cancellationToken.ThrowIfCancellationRequested();
        const string Note = "scope key \"Tenant\" is carried in Dictionary<string, string>, which WithScopeProperty does not read; it may also be carried as a pair. " + Suggest;
        FakeLogCollector collector = new();
        FakeLogger logger = new(collector, "Category");
        using (OrderScope(logger, 7))
        using (logger.BeginScope(new List<KeyValuePair<string, object?>> { new("CycleId", 1) }))
        using (logger.BeginScope(Strings("Tenant")))
            logger.Log(LogLevel.Information, new EventId(1), "m", null, static (state, _) => state);
        FakeLogRecord[] records =
        [
            collector.LatestRecord,
            InScopes(new Dictionary<string, object?>(StringComparer.Ordinal) { ["Tenant"] = "other" }, Strings("Tenant")),
            InScopes(Endless(), Strings("Tenant")),
            InScopes(Lazy(3), Strings("Tenant")),
            InScopes(default(ImmutableArray<KeyValuePair<string, object?>>), Strings("Tenant")),
        ];

        foreach (var record in records)
            await Assert.That(ScopePropertyShape.UnreadShapeNote(record, "Tenant")).IsEqualTo(Note);
    }

    /// <summary>When no scope carries the key at all there is no note.</summary>
    [Test]
    public async Task UnreadShapeNote_NoScopeCarriesKey_ReturnsNull(CancellationToken cancellationToken)
    {
        cancellationToken.ThrowIfCancellationRequested();
        var record = InScope(Strings("CycleId"));

        await Assert.That(ScopePropertyShape.UnreadShapeNote(record, "Tenant")).IsNull();
    }

    /// <summary>The listed collections of the base class library are read as unread shapes and named by their public
    /// types: sorted, concurrent, immutable and frozen dictionaries, a sorted list, and an immutable list of pairs; a
    /// frozen dictionary is named by its public base, not by the type behind it at run time, also by
    /// <c>GetScopeValue</c>.</summary>
    [Test]
    public async Task UnreadShapeNote_LibraryCollections_NamedByTheirPublicTypes(CancellationToken cancellationToken)
    {
        cancellationToken.ThrowIfCancellationRequested();
        Dictionary<string, string> source = Strings("Tenant");
        KeyValuePair<object, string>[] cases =
        [
            new(new SortedDictionary<string, string>(source, StringComparer.Ordinal), "SortedDictionary<string, string>"),
            new(new SortedList<string, string>(source, StringComparer.Ordinal), "SortedList<string, string>"),
            new(new ConcurrentDictionary<string, string>(source, StringComparer.Ordinal), "ConcurrentDictionary<string, string>"),
            new(source.ToImmutableDictionary(StringComparer.Ordinal), "ImmutableDictionary<string, string>"),
            new(source.ToImmutableSortedDictionary(StringComparer.Ordinal), "ImmutableSortedDictionary<string, string>"),
            new(source.ToFrozenDictionary(StringComparer.Ordinal), "FrozenDictionary<string, string>"),
            new(ImmutableList.Create(new KeyValuePair<string, string>("Tenant", "acme")), "ImmutableList<KeyValuePair<string, string>>"),
        ];
        var frozen = InScope(cases[5].Key);

        var missing = await Assert.That(() => frozen.GetScopeValue<object>("Tenant")).Throws<KeyNotFoundException>();

        foreach (var (scope, name) in cases)
            await Assert.That(ScopePropertyShape.UnreadShapeNote(InScope(scope), "Tenant")).IsEqualTo(NoteIn(name));
        await Assert.That(missing!.Message).Contains("a scope of type FrozenDictionary<string, string> carries it", StringComparison.Ordinal);
    }

    /// <summary>A type whose reading can run code other than the library's, or that is not on the list, is not read, so
    /// it is not named: a <c>ReadOnlyDictionary</c> (which reads the dictionary it wraps), and an immutable collection
    /// of pairs that is not listed (an <c>ImmutableSortedSet</c>); and a collection of a listed type that is not a
    /// key/value shape carries no key.</summary>
    [Test]
    public async Task UnreadShapeNote_TypesNotRead_ReturnNull(CancellationToken cancellationToken)
    {
        cancellationToken.ThrowIfCancellationRequested();
        var byKey = Comparer<KeyValuePair<string, string>>.Create(static (left, right) => string.CompareOrdinal(left.Key, right.Key));
        var wrapped = InScope(new ReadOnlyDictionary<string, string>(Strings("Tenant")));
        var unlisted = InScope(ImmutableSortedSet.Create(byKey, new KeyValuePair<string, string>("Tenant", "acme")));
        var numbers = InScope(new List<int> { 1, 2 });

        await Assert.That(ScopePropertyShape.UnreadShapeNote(wrapped, "Tenant")).IsNull();
        await Assert.That(ScopePropertyShape.UnreadShapeNote(unlisted, "Tenant")).IsNull();
        await Assert.That(ScopePropertyShape.UnreadShapeNote(numbers, "Tenant")).IsNull();
    }

    /// <summary>An array, whatever its rank and lower bound, and a list are read through the non-generic enumerator every
    /// array has, by their <c>KeyValuePair&lt;string, string?&gt;</c> and <c>KeyValuePair&lt;string, object?&gt;</c>
    /// elements, also after elements of another key or type, and named as C# writes them (<c>[*]</c> for one dimension
    /// with a lower bound other than zero, which C# cannot write); <c>GetScopeValue</c> names them too.</summary>
    [Test]
    public async Task UnreadShapeNote_ArraysOfAnyRankAndListsByTheirPairs_NamedAndRead(CancellationToken cancellationToken)
    {
        cancellationToken.ThrowIfCancellationRequested();
        KeyValuePair<object, string>[] cases =
        [
            new(new[] { new KeyValuePair<string, string>("Other", "x"), new("Tenant", "acme") }, "KeyValuePair<string, string>[]"),
            new(Filled(typeof(KeyValuePair<string, string>), [1, 2], null, new KeyValuePair<string, string>("Other", "x"), new KeyValuePair<string, string>("Tenant", "acme")), "KeyValuePair<string, string>[,]"),
            new(Filled(typeof(KeyValuePair<string, object>), [1, 1], null, new KeyValuePair<string, object?>("Tenant", 7)), "KeyValuePair<string, object>[,]"),
            new(Filled(typeof(KeyValuePair<string, string>), [1], [1], new KeyValuePair<string, string>("Tenant", "acme")), "KeyValuePair<string, string>[*]"),
            new(Filled(typeof(KeyValuePair<string, object>), [1], [1], new KeyValuePair<string, object?>("Tenant", 7)), "KeyValuePair<string, object>[*]"),
            new(new object[] { 7, new KeyValuePair<string, string>("Tenant", "acme") }, "object[]"),
            new(new List<object> { "x", new KeyValuePair<string, object?>("Tenant", 7) }, "List<object>"),
            new(new ValueType[] { 7, new KeyValuePair<string, string>("Tenant", "acme") }, "ValueType[]"),
        ];
        var square = InScope(cases[1].Key);

        var missing = await Assert.That(() => square.GetScopeValue<object>("Tenant")).Throws<KeyNotFoundException>();

        foreach (var (scope, name) in cases)
            await Assert.That(ScopePropertyShape.UnreadShapeNote(InScope(scope), "Tenant")).IsEqualTo(NoteIn(name));
        await Assert.That(missing!.Message).Contains("a scope of type KeyValuePair<string, string>[,] carries it", StringComparison.Ordinal);
    }

    /// <summary>An array or a list holds no key when no element is a pair with it: a jagged array (its elements are
    /// arrays), an array of pairs with a <see langword="null"/> key, an array or a list of texts; a scope that is no
    /// collection holds none either. A one-dimensional <c>KeyValuePair&lt;string, object?&gt;[]</c> is a pair scope, read
    /// by <c>WithScopeProperty</c>, so never by the notes.</summary>
    [Test]
    public async Task UnreadShapeNote_ArraysWithoutAPairOfTheKey_ReturnNull(CancellationToken cancellationToken)
    {
        cancellationToken.ThrowIfCancellationRequested();
        object[] scopes =
        [
            new[] { new[] { new KeyValuePair<string, string>("Tenant", "acme") } },
            Filled(typeof(KeyValuePair<string, string>), [1, 1], null),
            new object[] { "Tenant" },
            new List<object> { "Tenant" },
            42,
            new[] { new KeyValuePair<string, object?>("Tenant", "acme") },
        ];

        foreach (var scope in scopes)
            await Assert.That(ScopePropertyShape.UnreadShapeNote(InScope(scope), "Tenant")).IsNull();
        await Assert.That(InScope(scopes[^1]).GetScopeValue<string>("Tenant")).IsEqualTo("acme");
    }

    /// <summary>A sequence whose element type cannot hold a pair (a <c>byte[]</c>, a <c>List&lt;int&gt;</c>, an
    /// <c>ImmutableArray&lt;Guid&gt;</c>, a jagged array, an array of pointers) is not a shape the notes read, so it is
    /// never enumerated: an array of pointers, which throws <see cref="NotSupportedException"/> when it is enumerated,
    /// leaves <c>GetScopeValue</c> with its <see cref="KeyNotFoundException"/>, and its record without a note.</summary>
    [Test]
    public async Task SequencesThatCannotHoldAPair_AreNeverEnumerated(CancellationToken cancellationToken)
    {
        cancellationToken.ThrowIfCancellationRequested();
        var pointers = Array.CreateInstance(typeof(int).MakePointerType(), 1);
        IEnumerable[] sequences =
        [
            new byte[200_000],
            new List<int> { 1 },
            ImmutableArray.Create(Guid.Empty),
            new[] { new[] { new KeyValuePair<string, string>("Tenant", "acme") } },
            pointers,
        ];
        var record = InScope(pointers);

        var missing = await Assert.That(() => record.GetScopeValue<object>("Tenant")).Throws<KeyNotFoundException>();

        await Assert.That(() => Enumerate(pointers)).Throws<NotSupportedException>();
        foreach (var sequence in sequences)
            await Assert.That(ScopePropertyShape.UnreadShapeName(sequence)).IsNull();
        await Assert.That(ScopePropertyShape.UnreadShapeNote(record, "Tenant")).IsNull();
        await Assert.That(missing!.Message)
            .IsEqualTo("No scope of the record carries the key \"Tenant\": no scope of it is a sequence of KeyValuePair<string, object?> pairs.");
    }

    /// <summary>Reads every element of <paramref name="sequence"/> through its non-generic enumerator.</summary>
    /// <param name="sequence">The sequence.</param>
    /// <returns>How many elements it has.</returns>
    private static int Enumerate(IEnumerable sequence)
    {
        var count = 0;
        foreach (var element in sequence)
        {
            _ = element;
            count++;
        }

        return count;
    }

    /// <summary>One cache reads a scope that records share once per key: after the first record, a change to the scope
    /// does not change what the cache says of the next record for the same key, while a key asked for the first time,
    /// and a new cache, read the scope as it is now.</summary>
    [Test]
    public async Task ScopeShapeCache_ReadsASharedScopeOncePerKey(CancellationToken cancellationToken)
    {
        cancellationToken.ThrowIfCancellationRequested();
        var shared = Strings("Tenant");
        FakeLogCollector collector = new();
        FakeLogger logger = new(collector, "Category");
        using (logger.BeginScope(shared))
        {
            logger.Log(LogLevel.Information, new EventId(1), "first", null, static (state, _) => state);
            logger.Log(LogLevel.Information, new EventId(1), "second", null, static (state, _) => state);
        }

        var records = collector.GetSnapshot();
        ScopeShapeCache cache = new();

        var first = cache.WrongShapeScopeTypeNames(records[0], "Tenant");
        shared.Remove("Tenant");
        shared["Region"] = "eu";
        var second = cache.WrongShapeScopeTypeNames(records[1], "Tenant");
        var region = cache.WrongShapeScopeTypeNames(records[1], "Region");

        await Assert.That(first).IsEquivalentTo(["Dictionary<string, string>"]);
        await Assert.That(second).IsEquivalentTo(["Dictionary<string, string>"]);
        await Assert.That(region).IsEquivalentTo(["Dictionary<string, string>"]);
        await Assert.That(new ScopeShapeCache().WrongShapeScopeTypeNames(records[1], "Tenant")).IsNull();
    }

    /// <summary>Creates an array of <paramref name="elementType"/> with the given lengths and lower bounds, its first
    /// elements, in row order, set to <paramref name="elements"/>.</summary>
    /// <param name="elementType">The element type.</param>
    /// <param name="lengths">The length of each dimension.</param>
    /// <param name="lowerBounds">The lower bound of each dimension; zero for each when <see langword="null"/>.</param>
    /// <param name="elements">The first elements.</param>
    /// <returns>The array.</returns>
    private static Array Filled(Type elementType, int[] lengths, int[]? lowerBounds, params object[] elements)
    {
        var array = Array.CreateInstance(elementType, lengths, lowerBounds ?? new int[lengths.Length]);
        var index = new int[lengths.Length];
        for (var i = 0; i < elements.Length; i++)
        {
            var rest = i;
            for (var dimension = lengths.Length - 1; dimension >= 0; dimension--)
            {
                index[dimension] = array.GetLowerBound(dimension) + (rest % lengths[dimension]);
                rest /= lengths[dimension];
            }

            array.SetValue(elements[i], index);
        }

        return array;
    }

    /// <summary>Returns the note for <c>Tenant</c> carried in a scope of type <paramref name="type"/>.</summary>
    /// <param name="type">The scope type name.</param>
    /// <returns>The note.</returns>
    private static string NoteIn(string type)
        => "scope key \"Tenant\" is carried in " + type + ", which WithScopeProperty does not read; it may also be carried as a pair. " + Suggest;

    /// <summary>The line names one unread type with the record count, gives each type its own count when the records use
    /// several, and caps a long key.</summary>
    [Test]
    public async Task UnreadShapeLine_CountsEachType_AndCapsTheKey(CancellationToken cancellationToken)
    {
        cancellationToken.ThrowIfCancellationRequested();
        const string Tail = " " + Why + " " + Suggest;

        var one = ScopePropertyShape.UnreadShapeLine("Tenant", [new(["Dictionary<string, string>"], 2)]);
        var several = ScopePropertyShape.UnreadShapeLine("Tenant", [new(["Dictionary<string, string>"], 2), new(["Hashtable"], 1)]);
        var capped = ScopePropertyShape.UnreadShapeLine(new string('k', 2_001), [new(["Hashtable"], 1)]);

        await Assert.That(one).IsEqualTo(
            "WithScopeProperty key \"Tenant\": 2 captured record(s) carry it in a scope of type Dictionary<string, string>, which WithScopeProperty does not read; a record may also carry it as a pair." + Tail);
        await Assert.That(several).IsEqualTo(
            "WithScopeProperty key \"Tenant\": 3 captured record(s) carry it in scopes of types WithScopeProperty does not read (2 in Dictionary<string, string>, 1 in Hashtable); a record may also carry it as a pair." + Tail);
        await Assert.That(capped).StartsWith("WithScopeProperty key \"" + new string('k', 2_000) + "... (1 more character)\": 1", StringComparison.Ordinal);
    }

    /// <summary>T18: a record that carries the key in two unread shapes names both, in scope order, in the note and in
    /// the <c>GetScopeValue</c> message; two scopes of one type name it once.</summary>
    [Test]
    public async Task SeveralUnreadShapes_AreAllNamed(CancellationToken cancellationToken)
    {
        cancellationToken.ThrowIfCancellationRequested();
        var both = InScopes(new Hashtable(StringComparer.Ordinal) { ["Tenant"] = "acme" }, Strings("Tenant"));
        var twice = InScopes(Strings("Tenant"), Strings("Tenant"));

        var missing = await Assert.That(() => both.GetScopeValue<object>("Tenant")).Throws<KeyNotFoundException>();

        await Assert.That(ScopePropertyShape.UnreadShapeNote(both, "Tenant")).IsEqualTo(
            "scope key \"Tenant\" is carried in scopes of type Hashtable and Dictionary<string, string>, which WithScopeProperty does not read; it may also be carried as a pair. " + Suggest);
        await Assert.That(missing!.Message).StartsWith(
            "No scope of the record carries the key \"Tenant\" as a KeyValuePair<string, object?> pair: scopes of type Hashtable and Dictionary<string, string> carry it, which GetScopeValue and WithScopeProperty do not read. ",
            StringComparison.Ordinal);
        await Assert.That(ScopePropertyShape.UnreadShapeNote(twice, "Tenant")).IsEqualTo(
            "scope key \"Tenant\" is carried in Dictionary<string, string>, which WithScopeProperty does not read; it may also be carried as a pair. " + Suggest);
    }

    /// <summary>The line counts a record with the key in several unread shapes once, under all their types together, so
    /// the counts add up; one such set alone reads as scopes of those types. Names are listed as a sentence lists
    /// them.</summary>
    [Test]
    public async Task UnreadShapeLine_SeveralTypesOnOneRecord_CountedOnceTogether(CancellationToken cancellationToken)
    {
        cancellationToken.ThrowIfCancellationRequested();
        const string Lead = "WithScopeProperty key \"Tenant\": ";

        var alone = ScopePropertyShape.UnreadShapeLine("Tenant", [new(["Hashtable", "Dictionary<string, string>"], 1)]);
        var mixed = ScopePropertyShape.UnreadShapeLine(
            "Tenant", [new(["Hashtable", "Dictionary<string, string>"], 1), new(["Dictionary<string, string>"], 1)]);

        await Assert.That(alone).StartsWith(
            Lead + "1 captured record(s) carry it in scopes of type Hashtable and Dictionary<string, string>, which WithScopeProperty does not read; a record may also carry it as a pair. ",
            StringComparison.Ordinal);
        await Assert.That(mixed).StartsWith(
            Lead + "2 captured record(s) carry it in scopes of types WithScopeProperty does not read (1 in Hashtable and Dictionary<string, string>, 1 in Dictionary<string, string>); a record may also carry it as a pair. ",
            StringComparison.Ordinal);
        await Assert.That(ScopePropertyShape.Names(["A", "B", "C"])).IsEqualTo("A, B and C");
    }

    /// <summary>Types are named as C# writes them: keywords, nullable value types, arrays (also of more than one
    /// dimension; one dimension with a lower bound other than zero, which C# cannot write, as <c>[*]</c>), generic types
    /// with their arguments, and other types by their name.</summary>
    [Test]
    public async Task TypeName_WritesTypesAsCSharpDoes(CancellationToken cancellationToken)
    {
        cancellationToken.ThrowIfCancellationRequested();

        await Assert.That(FakeLogRecordScopeExtensions.TypeName(typeof(int))).IsEqualTo("int");
        await Assert.That(FakeLogRecordScopeExtensions.TypeName(typeof(long?))).IsEqualTo("long?");
        await Assert.That(FakeLogRecordScopeExtensions.TypeName(typeof(object))).IsEqualTo("object");
        await Assert.That(FakeLogRecordScopeExtensions.TypeName(typeof(KeyValuePair<string, string>[]))).IsEqualTo("KeyValuePair<string, string>[]");
        await Assert.That(FakeLogRecordScopeExtensions.TypeName(typeof(int[,]))).IsEqualTo("int[,]");
        await Assert.That(FakeLogRecordScopeExtensions.TypeName(typeof(int[,,]))).IsEqualTo("int[,,]");
        await Assert.That(FakeLogRecordScopeExtensions.TypeName(Array.CreateInstance(typeof(int), [1], [1]).GetType())).IsEqualTo("int[*]");
        await Assert.That(FakeLogRecordScopeExtensions.TypeName(typeof(int[][]))).IsEqualTo("int[][]");
        await Assert.That(FakeLogRecordScopeExtensions.TypeName(typeof(int[][,]))).IsEqualTo("int[][,]");
        await Assert.That(FakeLogRecordScopeExtensions.TypeName(typeof(int[,][]))).IsEqualTo("int[,][]");
        await Assert.That(FakeLogRecordScopeExtensions.TypeName(typeof(int?[][,,][]))).IsEqualTo("int?[][,,][]");
        await Assert.That(FakeLogRecordScopeExtensions.TypeName(typeof(List<int[][,]>[,]))).IsEqualTo("List<int[][,]>[,]");
        await Assert.That(FakeLogRecordScopeExtensions.TypeName(typeof(Dictionary<string, List<int?>>))).IsEqualTo("Dictionary<string, List<int?>>");
        await Assert.That(FakeLogRecordScopeExtensions.TypeName(typeof(DateTimeOffset))).IsEqualTo("DateTimeOffset");
    }

    /// <summary>A nested type is named after the types that declare it, each with its own type arguments (a type nested
    /// in a generic type carries that type's arguments at run time); a value tuple of two to seven elements is written
    /// with parentheses, one of one element by its generic name; <c>IntPtr</c> keeps that name, which C# accepts as well
    /// as <c>nint</c>. <c>GetScopeValue</c> names them so in its <see cref="InvalidCastException"/>.</summary>
    [Test]
    public async Task TypeName_NestedTypesAndTuples(CancellationToken cancellationToken)
    {
        cancellationToken.ThrowIfCancellationRequested();
        var record = InScope(new Dictionary<string, object?>(StringComparer.Ordinal)
        {
            ["Outer"] = new Outer<int>(1),
            ["Inner"] = new Outer<int>.Inner(1),
            ["Deeper"] = new Outer<int>.Deeper<string>(1, "a"),
            ["Tuple"] = (1, "a"),
        });

        var outer = await Assert.That(() => record.GetScopeValue<string>("Outer")).Throws<InvalidCastException>();
        var inner = await Assert.That(() => record.GetScopeValue<string>("Inner")).Throws<InvalidCastException>();
        var deeper = await Assert.That(() => record.GetScopeValue<string>("Deeper")).Throws<InvalidCastException>();
        var tuple = await Assert.That(() => record.GetScopeValue<string>("Tuple")).Throws<InvalidCastException>();

        await Assert.That(outer!.Message).Contains("is of type ScopePropertyShapeTests.Outer<int>,", StringComparison.Ordinal);
        await Assert.That(inner!.Message).IsEqualTo("The scope value under \"Inner\" is of type ScopePropertyShapeTests.Outer<int>.Inner, not the string asked for.");
        await Assert.That(deeper!.Message).Contains("is of type ScopePropertyShapeTests.Outer<int>.Deeper<string>,", StringComparison.Ordinal);
        await Assert.That(tuple!.Message).Contains("is of type (int, string),", StringComparison.Ordinal);
        await Assert.That(FakeLogRecordScopeExtensions.TypeName(typeof(Dictionary<string, Outer<int>.Inner[]>)))
            .IsEqualTo("Dictionary<string, ScopePropertyShapeTests.Outer<int>.Inner[]>");
        await Assert.That(FakeLogRecordScopeExtensions.TypeName(typeof(BadKey))).IsEqualTo("ScopePropertyShapeTests.BadKey");
        await Assert.That(FakeLogRecordScopeExtensions.TypeName(typeof((int, string)?))).IsEqualTo("(int, string)?");
        await Assert.That(FakeLogRecordScopeExtensions.TypeName(typeof(ValueTuple<int>))).IsEqualTo("ValueTuple<int>");
        await Assert.That(FakeLogRecordScopeExtensions.TypeName(typeof(IntPtr))).IsEqualTo("IntPtr");
    }

    /// <summary>A generic type with types nested in it, for <see cref="TypeName_NestedTypesAndTuples"/>.</summary>
    /// <typeparam name="T">Its type parameter.</typeparam>
    /// <param name="Value">Its value.</param>
    private sealed record Outer<T>(T Value)
    {
        /// <summary>A type nested in a generic type, generic at run time through it.</summary>
        /// <param name="Value">Its value.</param>
        internal sealed record Inner(T Value);

        /// <summary>A generic type nested in a generic type.</summary>
        /// <typeparam name="TOther">Its own type parameter.</typeparam>
        /// <param name="Value">Its value.</param>
        /// <param name="Other">Its other value.</param>
        internal sealed record Deeper<TOther>(T Value, TOther Other);
    }

    /// <summary>Returns pairs without end, none with the key <c>Tenant</c>.</summary>
    /// <returns>The pairs.</returns>
    private static IEnumerable<KeyValuePair<string, object?>> Endless()
    {
        for (var i = 0; i < int.MaxValue; i++)
            yield return new("k" + i.ToString(CultureInfo.InvariantCulture), "x");
    }

    /// <summary>A key whose text cannot be written: its <c>ToString()</c> throws.</summary>
    private sealed class BadKey
    {
        /// <inheritdoc/>
        public override string ToString() => Unwritable();

        /// <summary>Throws, as a key whose text cannot be written does.</summary>
        /// <returns>Never returns.</returns>
        private static string Unwritable() => throw new NotSupportedException("bad key");
    }

    /// <summary>A key/value shape of text pairs whose enumerator throws <see cref="NotSupportedException"/>.</summary>
    private sealed class ThrowingStringPairs : IReadOnlyCollection<KeyValuePair<string, string?>>
    {
        /// <inheritdoc/>
        public int Count => 1;

        /// <inheritdoc/>
        public IEnumerator<KeyValuePair<string, string?>> GetEnumerator() => throw new NotSupportedException("no enumeration");

        /// <inheritdoc/>
        IEnumerator IEnumerable.GetEnumerator() => GetEnumerator();
    }

    /// <summary>Returns <paramref name="count"/> pairs, not materialized, none with the key <c>Tenant</c>.</summary>
    /// <param name="count">The number of pairs.</param>
    /// <returns>The pairs.</returns>
    private static IEnumerable<KeyValuePair<string, object?>> Lazy(int count)
    {
        for (var i = 0; i < count; i++)
            yield return new("k" + i.ToString(CultureInfo.InvariantCulture), "x");
    }
}
