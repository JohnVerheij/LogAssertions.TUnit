using System;
using System.Collections.Generic;
using System.Globalization;
using System.Threading;
using System.Threading.Tasks;
using LogAssertions;
using Microsoft.Extensions.Logging;
using Microsoft.Extensions.Logging.Testing;

namespace LogAssertions.Tests;

/// <summary>
/// Pins <see cref="FakeLogRecordScopeExtensions.GetScopeValue{T}"/> (v0.18.0): the value of the innermost scope that
/// carries the key, as the object the scope holds; a missing key, a value of another type, and a scope that does not end
/// each throw with what they found.
/// </summary>
[Timeout(30_000)]
internal sealed class ScopeValueTests
{
    /// <summary>A scope created from a message template with two placeholders.</summary>
    private static readonly Func<ILogger, int, string, IDisposable?> CycleScope =
        LoggerMessage.DefineScope<int, string>("Cycle {CycleId} on {Line}");

    /// <summary>The innermost scope that carries the key gives the value; an outer scope gives a key the inner ones
    /// lack; the value is the object itself, of any type, also a JSON text with its escapes as logged.</summary>
    [Test]
    public async Task InnermostScopeGivesTheValue(CancellationToken cancellationToken)
    {
        cancellationToken.ThrowIfCancellationRequested();
        var payload = new int[] { 1, 2 };
        var record = InScopes(
            new Dictionary<string, object?>(StringComparer.Ordinal) { ["CycleId"] = "outer", ["Payload"] = payload },
            "a text scope",
            new Dictionary<string, object?>(StringComparer.Ordinal) { ["CycleId"] = "inner", ["Json"] = "{\"a\":\"\\u002B\"}" });

        await Assert.That(record.GetScopeValue<string>("CycleId")).IsEqualTo("inner");
        await Assert.That(record.GetScopeValue<int[]>("Payload")).IsSameReferenceAs(payload);
        await Assert.That(record.GetScopeValue<object>("Payload")).IsSameReferenceAs(payload);
        await Assert.That(record.GetScopeValue<string>("Json")).IsEqualTo("{\"a\":\"\\u002B\"}");
    }

    /// <summary>A scope created from a message template carries its placeholders, with their values as logged, and
    /// the template under <c>{OriginalFormat}</c>.</summary>
    [Test]
    public async Task TemplateScopeGivesItsPlaceholders(CancellationToken cancellationToken)
    {
        cancellationToken.ThrowIfCancellationRequested();
        FakeLogCollector collector = new();
        FakeLogger logger = new(collector, "Scopes");
        using (CycleScope(logger, 42, "L1"))
            logger.Log(LogLevel.Information, default, "m", null, static (state, _) => state);

        await Assert.That(collector.LatestRecord.GetScopeValue<int>("CycleId")).IsEqualTo(42);
        await Assert.That(collector.LatestRecord.GetScopeValue<string>("{OriginalFormat}")).IsEqualTo("Cycle {CycleId} on {Line}");
    }

    /// <summary>A <see langword="null"/> value reads as <see langword="null"/> for a type that can hold it, and throws
    /// for one that cannot; a value of another type throws and names both types.</summary>
    [Test]
    public async Task NullAndOtherTypes_ReadAsTheyCan(CancellationToken cancellationToken)
    {
        cancellationToken.ThrowIfCancellationRequested();
        var record = InScopes(new Dictionary<string, object?>(StringComparer.Ordinal) { ["Gone"] = null, ["Count"] = 3 });

        await Assert.That(record.GetScopeValue<string>("Gone")).IsNull();
        await Assert.That(record.GetScopeValue<int?>("Gone")).IsNull();
        var notNull = await Assert.That(() => record.GetScopeValue<int>("Gone")).Throws<InvalidCastException>();
        var otherType = await Assert.That(() => record.GetScopeValue<string>("Count")).Throws<InvalidCastException>();

        var widened = await Assert.That(() => record.GetScopeValue<long>("Count")).Throws<InvalidCastException>();
        var nullable = await Assert.That(() => record.GetScopeValue<long?>("Count")).Throws<InvalidCastException>();
        var generic = await Assert.That(() => record.GetScopeValue<List<int?>>("Count")).Throws<InvalidCastException>();

        await Assert.That(notNull!.Message).IsEqualTo("The scope value under \"Gone\" is null, which int cannot hold.");
        await Assert.That(otherType!.Message).IsEqualTo("The scope value under \"Count\" is of type int, not the string asked for.");
        await Assert.That(widened!.Message).IsEqualTo("The scope value under \"Count\" is of type int, not the long asked for.");
        await Assert.That(nullable!.Message).IsEqualTo("The scope value under \"Count\" is of type int, not the long? asked for.");
        await Assert.That(generic!.Message).IsEqualTo("The scope value under \"Count\" is of type int, not the List<int?> asked for.");
        await Assert.That(record.GetScopeValue<List<int?>>("Gone")).IsNull();
    }

    /// <summary>A key no scope carries throws and names the keys the scopes carry, each once, the first 20, then
    /// <c>... (more)</c>; a record without pair scopes says so.</summary>
    [Test]
    public async Task MissingKey_NamesTheKeysTheScopesCarry(CancellationToken cancellationToken)
    {
        cancellationToken.ThrowIfCancellationRequested();
        Dictionary<string, object?> many = new(StringComparer.Ordinal);
        for (var i = 0; i < 25; i++)
            many["k" + i.ToString("D2", CultureInfo.InvariantCulture)] = i;
        var record = InScopes(
            new Dictionary<string, object?>(StringComparer.Ordinal) { ["Tenant"] = "acme" },
            new Dictionary<string, object?>(StringComparer.Ordinal) { ["Tenant"] = "acme", ["CycleId"] = 1 });

        var missing = await Assert.That(() => record.GetScopeValue<string>("Typo")).Throws<KeyNotFoundException>();
        var crowded = await Assert.That(() => InScopes(many).GetScopeValue<object>("Typo")).Throws<KeyNotFoundException>();
        var none = await Assert.That(() => InScopes("a text scope").GetScopeValue<object>("Typo")).Throws<KeyNotFoundException>();

        await Assert.That(missing!.Message).IsEqualTo("No scope of the record carries the key \"Typo\"; the scopes carry: Tenant, CycleId.");
        await Assert.That(crowded!.Message).EndsWith("k18, k19, ... (more).", StringComparison.Ordinal);
        var strings = await Assert.That(() => InScopes(new Dictionary<string, string>(StringComparer.Ordinal) { ["Typo"] = "x" }).GetScopeValue<object>("Typo"))
            .Throws<KeyNotFoundException>();

        await Assert.That(none!.Message).IsEqualTo("No scope of the record carries the key \"Typo\": no scope of it is a sequence of KeyValuePair<string, object?> pairs.");
        var empty = await Assert.That(() => InScopes(new Dictionary<string, object?>(StringComparer.Ordinal)).GetScopeValue<object>("Typo"))
            .Throws<KeyNotFoundException>();

        await Assert.That(strings!.Message).Contains("a scope of type Dictionary<string, string> carries it", StringComparison.Ordinal);
        await Assert.That(strings.Message).Contains(ScopePropertyShape.ExportedShape, StringComparison.Ordinal);
        await Assert.That(empty!.Message).IsEqualTo("No scope of the record carries the key \"Typo\": its scopes of KeyValuePair<string, object?> pairs are empty.");
    }

    /// <summary>A scope that is not materialized is read until the key, and one that goes on past 1,000,000 pairs
    /// without it throws instead of reading on; a null key reads as the word null among the keys.</summary>
    [Test]
    public async Task LazyScope_IsReadUpToTheLimit(CancellationToken cancellationToken)
    {
        cancellationToken.ThrowIfCancellationRequested();

        await Assert.That(InScopes(Endless()).GetScopeValue<string>("k3")).IsEqualTo("x");
        var unended = await Assert.That(() => InScopes(Endless()).GetScopeValue<string>("Typo")).Throws<InvalidOperationException>();
        var nullKey = await Assert.That(() => InScopes(new List<KeyValuePair<string, object?>> { new(null!, 1) }).GetScopeValue<object>("Typo"))
            .Throws<KeyNotFoundException>();

        await Assert.That(unended!.Message).StartsWith(
            "GetScopeValue found no pair with the key \"Typo\" in the first 1,000,000 pairs of a scope that is not materialized (",
            StringComparison.Ordinal);
        await Assert.That(nullKey!.Message).EndsWith("the scopes carry: null.", StringComparison.Ordinal);
    }

    /// <summary>Within one scope the first pair with the key gives the value; an inner scope that carries the key is
    /// read before an endless outer one, which is then never read; an endless inner scope without the key throws, as the
    /// rest of it could hold a value that would shadow the outer one.</summary>
    [Test]
    public async Task OrderOfReading_DecidesTheValue(CancellationToken cancellationToken)
    {
        cancellationToken.ThrowIfCancellationRequested();
        List<KeyValuePair<string, object?>> twice = [new("Key", "first"), new("Key", "second")];
        var withKey = new Dictionary<string, object?>(StringComparer.Ordinal) { ["Key"] = "outer" };

        await Assert.That(InScopes(twice).GetScopeValue<string>("Key")).IsEqualTo("first");
        await Assert.That(InScopes(Endless(), withKey).GetScopeValue<string>("Key")).IsEqualTo("outer");
        await Assert.That(() => InScopes(withKey, Endless()).GetScopeValue<string>("Key")).Throws<InvalidOperationException>();
    }

    /// <summary>A <see langword="null"/> record or key throws <see cref="ArgumentNullException"/>.</summary>
    [Test]
    public async Task NullArguments_Throw(CancellationToken cancellationToken)
    {
        cancellationToken.ThrowIfCancellationRequested();
        var record = InScopes(new Dictionary<string, object?>(StringComparer.Ordinal) { ["Tenant"] = "acme" });

        await Assert.That(() => FakeLogRecordScopeExtensions.GetScopeValue<object>(null!, "Tenant")).Throws<ArgumentNullException>();
        await Assert.That(() => record.GetScopeValue<object>(null!)).Throws<ArgumentNullException>();
    }

    /// <summary>Returns the record logged inside <paramref name="scopes"/>, the first the outermost.</summary>
    /// <param name="scopes">The scopes.</param>
    /// <returns>The record.</returns>
    private static FakeLogRecord InScopes(params object[] scopes)
    {
        FakeLogCollector collector = new();
        FakeLogger logger = new(collector, "Scopes");
        List<IDisposable?> opened = [];
        foreach (var scope in scopes)
            opened.Add(logger.BeginScope(scope));
        logger.Log(LogLevel.Information, default, "m", null, static (state, _) => state);
        for (var i = opened.Count - 1; i >= 0; i--)
            opened[i]?.Dispose();
        return collector.LatestRecord;
    }

    /// <summary>Returns pairs without end, <c>kN=x</c>.</summary>
    /// <returns>The pairs.</returns>
    private static IEnumerable<KeyValuePair<string, object?>> Endless()
    {
        for (var i = 0; i < int.MaxValue; i++)
            yield return new("k" + i.ToString(CultureInfo.InvariantCulture), "x");
    }
}
