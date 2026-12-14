using System;
using System.Collections;
using System.Collections.Generic;
using System.Collections.Immutable;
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
    private const string Why = ScopePropertyShape.WhyNotCounted;

    /// <summary>What to log instead.</summary>
    private const string Suggest = ScopePropertyShape.SuggestMaterializedObjectPairs;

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

    /// <summary>The note names the unread shape when it is all the record says about the key.</summary>
    [Test]
    public async Task NoteWhenWrongShapeOnly_OnlyUnreadShapeCarriesKey_NamesTheShape(CancellationToken cancellationToken)
    {
        cancellationToken.ThrowIfCancellationRequested();
        var record = InScopes(new Dictionary<string, object?>(StringComparer.Ordinal) { ["Other"] = 1 }, Strings("Tenant"));

        await Assert.That(ScopePropertyShape.NoteWhenWrongShapeOnly(record, "Tenant")).IsEqualTo(
            "scope key \"Tenant\" is carried only in Dictionary<string, string>, which WithScopeProperty does not read. " + Suggest);
    }

    /// <summary>A readable pair scope that carries the key (with another value) means no note, even when another scope
    /// shape carries the key too.</summary>
    [Test]
    public async Task NoteWhenWrongShapeOnly_PairScopeCarriesKey_ReturnsNull(CancellationToken cancellationToken)
    {
        cancellationToken.ThrowIfCancellationRequested();
        var record = InScopes(new Dictionary<string, object?>(StringComparer.Ordinal) { ["Tenant"] = "other" }, Strings("Tenant"));

        await Assert.That(ScopePropertyShape.NoteWhenWrongShapeOnly(record, "Tenant")).IsNull();
    }

    /// <summary>When no scope carries the key at all there is no note.</summary>
    [Test]
    public async Task NoteWhenWrongShapeOnly_NoScopeCarriesKey_ReturnsNull(CancellationToken cancellationToken)
    {
        cancellationToken.ThrowIfCancellationRequested();
        var record = InScope(Strings("CycleId"));

        await Assert.That(ScopePropertyShape.NoteWhenWrongShapeOnly(record, "Tenant")).IsNull();
    }

    /// <summary>A pair scope that is not materialized is never read for a note (it can be endless, or readable only
    /// once), so it is not taken as lacking the key: no note, whether it ends or not.</summary>
    [Test]
    public async Task NoteWhenWrongShapeOnly_PairScopeNotMaterialized_ReturnsNull(CancellationToken cancellationToken)
    {
        cancellationToken.ThrowIfCancellationRequested();
        var endless = InScopes(Endless(), Strings("Tenant"));
        var ending = InScopes(Lazy(3), Strings("Tenant"));

        await Assert.That(ScopePropertyShape.NoteWhenWrongShapeOnly(endless, "Tenant")).IsNull();
        await Assert.That(ScopePropertyShape.NoteWhenWrongShapeOnly(ending, "Tenant")).IsNull();
    }

    /// <summary>T03: a pair scope whose reading throws, as a default <c>ImmutableArray&lt;T&gt;</c> does, leads to no
    /// note and no exception.</summary>
    [Test]
    public async Task NoteWhenWrongShapeOnly_UnreadablePairScope_ReturnsNull(CancellationToken cancellationToken)
    {
        cancellationToken.ThrowIfCancellationRequested();
        var record = InScopes(default(ImmutableArray<KeyValuePair<string, object?>>), Strings("Tenant"));

        await Assert.That(ScopePropertyShape.NoteWhenWrongShapeOnly(record, "Tenant")).IsNull();
    }

    /// <summary>With other keys, a record counts only when it carries each of them in some scope: as a pair or in an
    /// unread shape. Keys only, no values.</summary>
    [Test]
    public async Task UnreadShapeOnly_WithOtherKeys_CountsOnlyRecordsCarryingThem(CancellationToken cancellationToken)
    {
        cancellationToken.ThrowIfCancellationRequested();
        var pairOther = InScopes(new Dictionary<string, object?>(StringComparer.Ordinal) { ["B"] = 42 }, Strings("A"));
        var unreadOther = InScope(Strings("A", "B"));

        await Assert.That(ScopePropertyShape.UnreadShapeOnlyAlongside(pairOther, "A", ["B"])!.Single()).IsEqualTo("Dictionary<string, string>");
        await Assert.That(ScopePropertyShape.UnreadShapeOnlyAlongside(unreadOther, "A", ["B"])!.Single()).IsEqualTo("Dictionary<string, string>");
        await Assert.That(ScopePropertyShape.UnreadShapeOnlyAlongside(pairOther, "A", ["C"])).IsNull();
        await Assert.That(ScopePropertyShape.UnreadShapeOnlyAlongside(pairOther, "B", ["A"])).IsNull();
    }

    /// <summary>The line names one unread type with the record count, gives each type its own count when the records use
    /// several, says when only records carrying the other keys were counted, and caps a long key.</summary>
    [Test]
    public async Task UnreadShapeLine_CountsEachType_AndCapsTheKey(CancellationToken cancellationToken)
    {
        cancellationToken.ThrowIfCancellationRequested();
        const string Tail = " " + Why + " " + Suggest;

        var one = ScopePropertyShape.UnreadShapeLine("Tenant", [new(["Dictionary<string, string>"], 2)], otherKeys: false);
        var several = ScopePropertyShape.UnreadShapeLine("Tenant", [new(["Dictionary<string, string>"], 2), new(["Hashtable"], 1)], otherKeys: true);
        var capped = ScopePropertyShape.UnreadShapeLine(new string('k', 2_001), [new(["Hashtable"], 1)], otherKeys: false);

        await Assert.That(one).IsEqualTo(
            "WithScopeProperty key \"Tenant\": 2 captured record(s) carry it only in a scope of type Dictionary<string, string>, which WithScopeProperty does not read." + Tail);
        await Assert.That(several).IsEqualTo(
            "WithScopeProperty key \"Tenant\": 3 captured record(s) that also carry the other WithScopeProperty keys asked for carry it only in scopes of types WithScopeProperty does not read (2 in Dictionary<string, string>, 1 in Hashtable)." + Tail);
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

        await Assert.That(ScopePropertyShape.NoteWhenWrongShapeOnly(both, "Tenant")).IsEqualTo(
            "scope key \"Tenant\" is carried only in scopes of type Hashtable and Dictionary<string, string>, which WithScopeProperty does not read. " + Suggest);
        await Assert.That(missing!.Message).StartsWith(
            "No scope of the record carries the key \"Tenant\" as a KeyValuePair<string, object?> pair: scopes of type Hashtable and Dictionary<string, string> carry it, which GetScopeValue and WithScopeProperty do not read. ",
            StringComparison.Ordinal);
        await Assert.That(ScopePropertyShape.NoteWhenWrongShapeOnly(twice, "Tenant")).IsEqualTo(
            "scope key \"Tenant\" is carried only in Dictionary<string, string>, which WithScopeProperty does not read. " + Suggest);
    }

    /// <summary>The line counts a record with the key in several unread shapes once, under all their types together, so
    /// the counts add up; one such set alone reads as scopes of those types. Names are listed as a sentence lists
    /// them.</summary>
    [Test]
    public async Task UnreadShapeLine_SeveralTypesOnOneRecord_CountedOnceTogether(CancellationToken cancellationToken)
    {
        cancellationToken.ThrowIfCancellationRequested();
        const string Lead = "WithScopeProperty key \"Tenant\": ";

        var alone = ScopePropertyShape.UnreadShapeLine("Tenant", [new(["Hashtable", "Dictionary<string, string>"], 1)], otherKeys: false);
        var mixed = ScopePropertyShape.UnreadShapeLine(
            "Tenant", [new(["Hashtable", "Dictionary<string, string>"], 1), new(["Dictionary<string, string>"], 1)], otherKeys: false);

        await Assert.That(alone).StartsWith(
            Lead + "1 captured record(s) carry it only in scopes of type Hashtable and Dictionary<string, string>, which WithScopeProperty does not read. ",
            StringComparison.Ordinal);
        await Assert.That(mixed).StartsWith(
            Lead + "2 captured record(s) carry it only in scopes of types WithScopeProperty does not read (1 in Hashtable and Dictionary<string, string>, 1 in Dictionary<string, string>). ",
            StringComparison.Ordinal);
        await Assert.That(ScopePropertyShape.Names(["A", "B", "C"])).IsEqualTo("A, B and C");
    }

    /// <summary>Types are named as C# writes them: keywords, nullable value types, arrays (also of more than one
    /// dimension), generic types with their arguments, and other types by their name.</summary>
    [Test]
    public async Task TypeName_WritesTypesAsCSharpDoes(CancellationToken cancellationToken)
    {
        cancellationToken.ThrowIfCancellationRequested();

        await Assert.That(FakeLogRecordScopeExtensions.TypeName(typeof(int))).IsEqualTo("int");
        await Assert.That(FakeLogRecordScopeExtensions.TypeName(typeof(long?))).IsEqualTo("long?");
        await Assert.That(FakeLogRecordScopeExtensions.TypeName(typeof(object))).IsEqualTo("object");
        await Assert.That(FakeLogRecordScopeExtensions.TypeName(typeof(KeyValuePair<string, string>[]))).IsEqualTo("KeyValuePair<string, string>[]");
        await Assert.That(FakeLogRecordScopeExtensions.TypeName(typeof(int[,]))).IsEqualTo("int[,]");
        await Assert.That(FakeLogRecordScopeExtensions.TypeName(typeof(Dictionary<string, List<int?>>))).IsEqualTo("Dictionary<string, List<int?>>");
        await Assert.That(FakeLogRecordScopeExtensions.TypeName(typeof(DateTimeOffset))).IsEqualTo("DateTimeOffset");
    }

    /// <summary>Returns pairs without end, none with the key <c>Tenant</c>.</summary>
    /// <returns>The pairs.</returns>
    private static IEnumerable<KeyValuePair<string, object?>> Endless()
    {
        for (var i = 0; i < int.MaxValue; i++)
            yield return new("k" + i.ToString(CultureInfo.InvariantCulture), "x");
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
