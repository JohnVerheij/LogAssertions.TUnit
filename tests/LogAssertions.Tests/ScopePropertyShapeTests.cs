using System;
using System.Collections;
using System.Collections.Generic;
using System.Globalization;
using System.Threading;
using System.Threading.Tasks;
using LogAssertions;
using Microsoft.Extensions.Logging;
using Microsoft.Extensions.Logging.Testing;

namespace LogAssertions.Tests;

/// <summary>Pins scope-shape failure text for <see cref="LogFilter.WithScopeProperty(string)"/> and
/// <see cref="FakeLogRecordScopeExtensions.GetScopeValue{T}"/> (v0.19.0).</summary>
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

    /// <summary><see cref="FakeLogRecordScopeExtensions.GetScopeValue{T}"/> names a
    /// <c>Dictionary&lt;string, string&gt;</c> scope that carries the key.</summary>
    [Test]
    public async Task GetScopeValue_WrongShapeScope_ExplainsWhyItDoesNotCount(CancellationToken cancellationToken)
    {
        cancellationToken.ThrowIfCancellationRequested();
        var record = InScope(new Dictionary<string, string>(StringComparer.Ordinal) { ["Tenant"] = "acme" });

        var missing = await Assert.That(() => record.GetScopeValue<object>("Tenant")).Throws<KeyNotFoundException>();

        await Assert.That(missing!.Message).Contains("Dictionary`2", StringComparison.Ordinal);
        await Assert.That(missing.Message).Contains("GetScopeValue and WithScopeProperty do not read", StringComparison.Ordinal);
        await Assert.That(missing.Message).Contains(Why, StringComparison.Ordinal);
        await Assert.That(missing.Message).Contains(Suggest, StringComparison.Ordinal);
    }

    /// <summary>A non-generic dictionary scope is diagnosed the same way.</summary>
    [Test]
    public async Task GetScopeValue_HashtableScope_IsDiagnosed(CancellationToken cancellationToken)
    {
        cancellationToken.ThrowIfCancellationRequested();
        var record = InScope(new Hashtable(StringComparer.Ordinal) { ["Tenant"] = "acme" });

        var missing = await Assert.That(() => record.GetScopeValue<object>("Tenant")).Throws<KeyNotFoundException>();

        await Assert.That(missing!.Message).Contains("Hashtable", StringComparison.Ordinal);
        await Assert.That(missing.Message).Contains(Why, StringComparison.Ordinal);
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

    /// <summary>A readable pair scope that carries the key (with another value) means no wrong-shape note, even when
    /// another scope shape carries the key too.</summary>
    [Test]
    public async Task NoteWhenWrongShapeOnly_PairScopeCarriesKey_ReturnsNull(CancellationToken cancellationToken)
    {
        cancellationToken.ThrowIfCancellationRequested();
        FakeLogCollector collector = new();
        FakeLogger logger = new(collector, "Category");
        using (logger.BeginScope(new Dictionary<string, object?>(StringComparer.Ordinal) { ["Tenant"] = "other" }))
        using (logger.BeginScope(new Dictionary<string, string>(StringComparer.Ordinal) { ["Tenant"] = "acme" }))
            logger.Log(LogLevel.Information, new EventId(1), "m", null, static (state, _) => state);

        await Assert.That(ScopePropertyShape.NoteWhenWrongShapeOnly(collector.LatestRecord, "Tenant")).IsNull();
    }

    /// <summary>When no scope carries the key at all there is no note.</summary>
    [Test]
    public async Task NoteWhenWrongShapeOnly_NoScopeCarriesKey_ReturnsNull(CancellationToken cancellationToken)
    {
        cancellationToken.ThrowIfCancellationRequested();
        var record = InScope(new Dictionary<string, string>(StringComparer.Ordinal) { ["CycleId"] = "1" });

        await Assert.That(ScopePropertyShape.NoteWhenWrongShapeOnly(record, "Tenant")).IsNull();
    }

    /// <summary>When only an unread scope shape carries the key, the note names that shape, so this suite covers both
    /// outcomes of the check on its own.</summary>
    [Test]
    public async Task NoteWhenWrongShapeOnly_OnlyUnreadShapeCarriesKey_NamesTheShape(CancellationToken cancellationToken)
    {
        cancellationToken.ThrowIfCancellationRequested();
        var record = InScope(new Dictionary<string, string>(StringComparer.Ordinal) { ["Tenant"] = "acme" });

        await Assert.That(ScopePropertyShape.NoteWhenWrongShapeOnly(record, "Tenant")).IsNotNull().And.Contains("Dictionary");
    }
}
