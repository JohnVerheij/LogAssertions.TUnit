using System;
using System.Collections;
using System.Collections.Frozen;
using System.Collections.Generic;
using System.Collections.Immutable;
using System.Diagnostics;
using System.Globalization;
using System.Linq;
using System.Text;
using System.Threading;
using System.Threading.Tasks;
using LogAssertions;
using Microsoft.Extensions.Logging;
using Microsoft.Extensions.Logging.Testing;
using TUnit.Assertions.Core;
using TUnit.Assertions.Exceptions;

namespace LogAssertions.TUnit.Tests;

/// <summary>
/// Pins the scope-shape diagnosis of <c>WithScopeProperty</c> on the fluent chain (v0.19.0): it only adds to a failure
/// (a line per key after the headline of a failure with too few matches or of one in place of the count, a note under
/// each listed record), never changes whether an assertion passes, never runs a filter or predicate of the test, and
/// never throws for a scope it cannot read. Every outcome is the one of v0.18.0.
/// </summary>
[Timeout(10_000)]
internal sealed class ScopePropertyShapeCheckTests
{
    /// <summary>What a failure advises to log instead.</summary>
    private const string Suggest = "Use Dictionary<string, object?> (or a list of KeyValuePair<string, object?> pairs) for the scope.";

    /// <summary>What a failure says of the exporters.</summary>
    private const string Exported =
        "The OpenTelemetry OTLP exporter and the JSON console formatter export a scope as properties only when it is an IEnumerable<KeyValuePair<string, object?>>; the OTLP exporter leaves any other scope out, and the JSON console formatter writes it as one text value.";

    /// <summary>The line for one <c>Dictionary&lt;string, string&gt;</c> record carrying <c>Tenant</c>.</summary>
    private const string TenantLine =
        "WithScopeProperty key \"Tenant\": 1 captured record(s) carry it in a scope of type Dictionary<string, string>, which WithScopeProperty does not read; a record may also carry it as a pair. "
        + Exported + " " + Suggest;

    /// <summary>The note under a record that carries <c>Tenant</c> in a <c>Dictionary&lt;string, string&gt;</c>.</summary>
    private const string TenantNote =
        "scope key \"Tenant\" is carried in Dictionary<string, string>, which WithScopeProperty does not read; it may also be carried as a pair. " + Suggest;

    /// <summary>The definition of <c>Item {ItemId} failed</c>, whose records share their keys.</summary>
    private static readonly LogDefinition ItemFailed =
        LogDefinition.Create(new EventId(9, "ItemFailed"), LogLevel.Warning, "Item {ItemId} failed", ["ItemId"]);

    /// <summary>Returns the line for <paramref name="key"/> carried by one record in a
    /// <c>Dictionary&lt;string, string&gt;</c>.</summary>
    /// <param name="key">The scope key.</param>
    /// <returns>The line.</returns>
    private static string LineFor(string key)
        => "WithScopeProperty key \"" + key + "\": 1 captured record(s) carry it in a scope of type Dictionary<string, string>, which WithScopeProperty does not read; a record may also carry it as a pair. "
            + Exported + " " + Suggest;

    /// <summary>Logs two records of <see cref="ItemFailed"/>: one in a pair scope with <c>Tenant</c>, one in a
    /// <c>Dictionary&lt;string, string&gt;</c> scope with <c>Tenant</c>.</summary>
    /// <returns>The collector.</returns>
    private static FakeLogCollector ItemFailedInBothShapes()
    {
        FakeLogCollector collector = new();
        FakeLogger logger = new(collector, "Category");
        using (logger.BeginScope(new Dictionary<string, object?>(StringComparer.Ordinal) { ["Tenant"] = "acme" }))
            TestLogMessages.ItemFailed(logger, "A-1");
        using (logger.BeginScope(new Dictionary<string, string>(StringComparer.Ordinal) { ["Tenant"] = "acme" }))
            TestLogMessages.ItemFailed(logger, "A-2");
        return collector;
    }

    /// <summary>Logs one record inside a <c>Dictionary&lt;string, string&gt;</c> scope.</summary>
    /// <param name="key">The scope key.</param>
    /// <param name="value">The scope value.</param>
    /// <returns>The collector.</returns>
    private static FakeLogCollector ScopedStrings(string key = "Tenant", string value = "acme")
    {
        FakeLogCollector collector = new();
        FakeLogger logger = new(collector, "Category");
        using (logger.BeginScope(new Dictionary<string, string>(StringComparer.Ordinal) { [key] = value }))
            DirectLog.Write(logger, "m");
        return collector;
    }

    /// <summary>T13: a failure with too few matches keeps its headline, adds the line after it, and notes the record.</summary>
    [Test]
    public async Task HasLogged_UnreadShape_FailsAsBefore_WithTheLineAndTheNote(CancellationToken cancellationToken)
    {
        cancellationToken.ThrowIfCancellationRequested();
        var collector = ScopedStrings();

        var failure = await CatchAsync(async () => await Assert.That(collector).HasLogged().WithScopeProperty("Tenant", "acme").Once());

        await Assert.That(failure!.Message).Contains("but 0 record(s) matched" + Environment.NewLine + TenantLine, StringComparison.Ordinal);
        await Assert.That(failure.Message).Contains("Captured records (1 total):", StringComparison.Ordinal);
        await Assert.That(failure.Message).Contains(TenantNote, StringComparison.Ordinal);
    }

    /// <summary>T04/T04b: a count that admits zero passes, as in v0.18.0.</summary>
    [Test]
    public async Task HasLogged_CountAdmittingZero_WithUnreadShape_PassesAsBefore(CancellationToken cancellationToken)
    {
        cancellationToken.ThrowIfCancellationRequested();
        var collector = ScopedStrings();

        await Assert.That(collector).HasLogged().WithScopeProperty("Tenant").Never();
        await Assert.That(collector).HasLogged().WithScopeProperty("Tenant", "other").AtMost(2);
        await Assert.That(collector).HasLogged().WithScopeProperty("Tenant").Exactly(0);
        await Assert.That(collector).HasLogged().WithScopeProperty("Tenant").Between(0, 2);
    }

    /// <summary>T10/T02: <c>HasNotLogged</c> passes, as in v0.18.0, also with a <c>Where</c> that reads the scope value:
    /// nothing runs it on a record the matching did not.</summary>
    [Test]
    public async Task HasNotLogged_UnreadShape_PassesAsBefore(CancellationToken cancellationToken)
    {
        cancellationToken.ThrowIfCancellationRequested();
        var collector = ScopedStrings("Tenant", "ok");

        await Assert.That(collector).HasNotLogged().WithScopeProperty("Tenant", "blocked");
        await Assert.That(collector).HasNotLogged().WithScopeProperty("Tenant");
        await Assert.That(collector).HasNotLogged().WithScopeProperty("Tenant").Where(r => string.Equals(r.GetScopeValue<string>("Tenant"), "blocked", StringComparison.Ordinal));
    }

    /// <summary>T01: a <c>Where</c> after the scope check fails the assertion as in v0.18.0; the diagnosis never runs
    /// it, so its <see cref="KeyNotFoundException"/> cannot replace the failure.</summary>
    [Test]
    public async Task HasLogged_WhereReadingTheScope_FailsAsBefore_PredicateNeverRun(CancellationToken cancellationToken)
    {
        cancellationToken.ThrowIfCancellationRequested();
        var collector = ScopedStrings();
        var runs = 0;

        var failure = await CatchAsync(async () => await Assert.That(collector).HasLogged().WithScopeProperty("Tenant")
            .Where(r => ++runs > 0 && string.Equals(r.GetScopeValue<string>("Tenant"), "acme", StringComparison.Ordinal)));

        await Assert.That(failure!.Message).Contains("but 0 record(s) matched" + Environment.NewLine + TenantLine, StringComparison.Ordinal);
        await Assert.That(failure.Message).Contains(TenantNote, StringComparison.Ordinal);
        await Assert.That(runs).IsEqualTo(0);
    }

    /// <summary>T02b: inside <c>Assert.Multiple()</c> the failure is recorded and the next assertion runs.</summary>
    [Test]
    public async Task AssertMultiple_HasLoggedWithWhere_RecordsTheFailureAndGoesOn(CancellationToken cancellationToken)
    {
        cancellationToken.ThrowIfCancellationRequested();
        var collector = ScopedStrings();
        var nextRan = false;

        var reported = await CatchAsync(async () =>
        {
            using (Assert.Multiple())
            {
                await Assert.That(collector).HasLogged().WithScopeProperty("Tenant").Where(r => string.Equals(r.GetScopeValue<string>("Tenant"), "acme", StringComparison.Ordinal));
                nextRan = true;
                await Assert.That(collector).HasLogged().WithScopeProperty("Region");
            }
        });

        await Assert.That(nextRan).IsTrue();
        await Assert.That(reported!.Message).Contains("0 record(s) matched", StringComparison.Ordinal);
        await Assert.That(reported.Message).Contains("matching: Scope Region present", StringComparison.Ordinal);
    }

    /// <summary>T12: the value predicate of another scope check never runs for the diagnosis; the line states the fact
    /// about the key in the unread shape.</summary>
    [Test]
    public async Task HasLogged_OtherCheckWithPredicate_PredicateNeverRun(CancellationToken cancellationToken)
    {
        cancellationToken.ThrowIfCancellationRequested();
        FakeLogCollector collector = new();
        FakeLogger logger = new(collector, "Category");
        using (logger.BeginScope(new Dictionary<string, object?>(StringComparer.Ordinal) { ["B"] = 42 }))
        using (logger.BeginScope(new Dictionary<string, string>(StringComparer.Ordinal) { ["A"] = "1" }))
            DirectLog.Write(logger, "m");
        var runs = 0;

        var failure = await CatchAsync(async () => await Assert.That(collector).HasLogged()
            .WithScopeProperty("A").WithScopeProperty("B", v => ++runs > 0 && ((string)v!).Length > 0));

        await Assert.That(failure!.Message).Contains(
            "but 0 record(s) matched" + Environment.NewLine + "WithScopeProperty key \"A\": 1 captured record(s) carry it in a scope of type Dictionary<string, string>",
            StringComparison.Ordinal);
        await Assert.That(runs).IsEqualTo(0);
    }

    /// <summary>The line and the note state facts about the scopes, not that a record would match: a record that lacks
    /// another scope key of the chain still counts, and its note stays.</summary>
    [Test]
    public async Task HasLogged_AnotherScopeKeyAbsent_LineAndNoteStateTheFact(CancellationToken cancellationToken)
    {
        cancellationToken.ThrowIfCancellationRequested();
        var collector = ScopedStrings("A", "1");

        var failure = await CatchAsync(async () => await Assert.That(collector).HasLogged().WithScopeProperty("A").WithScopeProperty("B"));

        await Assert.That(failure!.Message).Contains(
            "but 0 record(s) matched" + Environment.NewLine + "WithScopeProperty key \"A\": 1 captured record(s) carry it in a scope of type Dictionary<string, string>",
            StringComparison.Ordinal);
        await Assert.That(failure.Message).Contains("scope key \"A\" is carried in Dictionary<string, string>", StringComparison.Ordinal);
    }

    /// <summary>T15/T16: the guard idiom (a scope check, then a <c>Where</c> that reads another scope value) passes as in
    /// v0.18.0 when no record has the checked value.</summary>
    [Test]
    public async Task GuardIdiom_WhereAfterScopeCheck_PassesAsBefore(CancellationToken cancellationToken)
    {
        cancellationToken.ThrowIfCancellationRequested();
        FakeLogCollector collector = new();
        FakeLogger logger = new(collector, "Category");
        using (logger.BeginScope(new Dictionary<string, object?>(StringComparer.Ordinal) { ["Kind"] = "payment" }))
            DirectLog.Write(logger, "paid");
        using (logger.BeginScope(new Dictionary<string, object?>(StringComparer.Ordinal) { ["Kind"] = "order", ["OrderId"] = 7 }))
            DirectLog.Write(logger, "ordered");

        await Assert.That(collector).HasNotLogged().WithScopeProperty("Kind", "order").Where(r => r.GetScopeValue<int>("OrderId") < 0);
        await Assert.That(collector).HasLogged().WithScopeProperty("Kind", "refund").Where(r => r.GetScopeValue<int>("OrderId") < 0).Never();
    }

    /// <summary>T03/T03b/T03c: a pair scope whose reading throws (a default <c>ImmutableArray</c>), never read by the
    /// diagnosis, leaves the failure of v0.18.0 as it is; the record's unread shape is noted, and a failure with too few
    /// matches adds the line.</summary>
    [Test]
    public async Task UnreadablePairScope_FailuresAsBefore_UnreadShapeNoted(CancellationToken cancellationToken)
    {
        FakeLogCollector collector = new();
        FakeLogger logger = new(collector, "Category");
        using (logger.BeginScope(new Dictionary<string, object?>(StringComparer.Ordinal) { ["Tenant"] = "a" }))
        {
            DirectLog.Write(logger, "w1", LogLevel.Warning);
            DirectLog.Write(logger, "w2", LogLevel.Warning);
        }

        using (logger.BeginScope(default(ImmutableArray<KeyValuePair<string, object?>>)))
        using (logger.BeginScope(new Dictionary<string, string>(StringComparer.Ordinal) { ["Tenant"] = "acme" }))
            DirectLog.Write(logger, "m");

        var none = await CatchAsync(async () => await Assert.That(collector).HasLogged().AtLevel(LogLevel.Error).WithScopeProperty("Tenant"));
        var many = await CatchAsync(async () => await Assert.That(collector).HasLogged().AtLevel(LogLevel.Warning).WithScopeProperty("Tenant").Once());
        var waited = await CatchAsync(async () => await Assert.That(collector).WillLog(TimeSpan.FromSeconds(5), cancellationToken)
            .AtLevel(LogLevel.Warning).WithScopeProperty("Tenant").Once());

        await Assert.That(none!.Message).Contains("but 0 record(s) matched" + Environment.NewLine + TenantLine, StringComparison.Ordinal);
        await Assert.That(many!.Message).Contains("but 2 record(s) matched" + Environment.NewLine + Environment.NewLine, StringComparison.Ordinal);
        await Assert.That(waited!.Message).Contains("2 record(s) matched, more than the maximum of 1", StringComparison.Ordinal);
        foreach (var message in new[] { none.Message, many.Message, waited.Message })
            await Assert.That(message).Contains(TenantNote, StringComparison.Ordinal);
    }

    /// <summary>T05/T14: a sequence keeps its step failure; a failed step without a scope check gets no line and no
    /// note, also when a later step has one.</summary>
    [Test]
    public async Task HasLoggedSequence_FailedStepWithoutScopeCheck_AsBefore(CancellationToken cancellationToken)
    {
        cancellationToken.ThrowIfCancellationRequested();
        FakeLogCollector collector = new();
        FakeLogger logger = new(collector, "Category");
        DirectLog.Write(logger, "a");
        using (logger.BeginScope(new Dictionary<string, string>(StringComparer.Ordinal) { ["Tenant"] = "acme" }))
            DirectLog.Write(logger, "done");

        var simple = await CatchAsync(async () => await Assert.That(collector).HasLoggedSequence()
            .Containing("start", StringComparison.Ordinal)
            .Then().Containing("done", StringComparison.Ordinal).WithScopeProperty("Tenant"));
        var group = await CatchAsync(async () => await Assert.That(collector).HasLoggedSequence()
            .Containing("zzz", StringComparison.Ordinal)
            .ThenAnyOrder(s => s.Containing("a", StringComparison.Ordinal), s => s.WithScopeProperty("Tenant")));

        await Assert.That(simple!.Message).Contains("but Step 1 did not match" + Environment.NewLine + "Step filters: Message contains \"start\" (Ordinal)" + Environment.NewLine + Environment.NewLine + "Captured records", StringComparison.Ordinal);
        await Assert.That(group!.Message).Contains("but Step 1 did not match", StringComparison.Ordinal);
        foreach (var message in new[] { simple.Message, group.Message })
        {
            await Assert.That(message).DoesNotContain("WithScopeProperty key", StringComparison.Ordinal);
            await Assert.That(message).DoesNotContain("carried in", StringComparison.Ordinal);
        }
    }

    /// <summary>T06/T06b: the failed step keeps its text and gets the line and the note for its own key; with the key in a
    /// pair scope the same failure has neither.</summary>
    [Test]
    public async Task HasLoggedSequence_FailedStepWithScopeCheck_KeepsItsText_AddsLineAndNote(CancellationToken cancellationToken)
    {
        cancellationToken.ThrowIfCancellationRequested();
        var unread = InOrder(new Dictionary<string, string>(StringComparer.Ordinal) { ["Tenant"] = "acme" });
        var pairs = InOrder(new Dictionary<string, object?>(StringComparer.Ordinal) { ["Tenant"] = "acme" });

        var withShape = await CatchAsync(async () => await Assert.That(unread).HasLoggedSequence()
            .Containing("start", StringComparison.Ordinal)
            .Then().Containing("done", StringComparison.Ordinal).WithScopeProperty("Tenant"));
        var withPairs = await CatchAsync(async () => await Assert.That(pairs).HasLoggedSequence()
            .Containing("start", StringComparison.Ordinal)
            .Then().Containing("done", StringComparison.Ordinal).WithScopeProperty("Tenant"));

        await Assert.That(withShape!.Message).Contains(
            "but Step 2 did not match" + Environment.NewLine + "Step filters: Message contains \"done\" (Ordinal) + Scope Tenant present" + Environment.NewLine + TenantLine,
            StringComparison.Ordinal);
        await Assert.That(withShape.Message).Contains(TenantNote, StringComparison.Ordinal);
        await Assert.That(withPairs!.Message).Contains("but Step 2 did not match", StringComparison.Ordinal);
        await Assert.That(withPairs.Message).DoesNotContain("WithScopeProperty key", StringComparison.Ordinal);
        await Assert.That(withPairs.Message).DoesNotContain("carried in", StringComparison.Ordinal);
    }

    /// <summary>A failed any-order group gets a line for each key of all its sub-steps, each key once, in sub-step order,
    /// right after its sub-step lines.</summary>
    [Test]
    public async Task HasLoggedSequence_FailedAnyOrderGroup_AddsLinesForTheKeysOfItsSubSteps(CancellationToken cancellationToken)
    {
        cancellationToken.ThrowIfCancellationRequested();
        FakeLogCollector collector = new();
        FakeLogger logger = new(collector, "Category");
        DirectLog.Write(logger, "start");
        using (logger.BeginScope(new Dictionary<string, string>(StringComparer.Ordinal) { ["Tenant"] = "acme", ["Region"] = "eu" }))
            DirectLog.Write(logger, "b");

        var failure = await CatchAsync(async () => await Assert.That(collector).HasLoggedSequence()
            .Containing("start", StringComparison.Ordinal)
            .ThenAnyOrder(
                s => s.Containing("b", StringComparison.Ordinal).WithScopeProperty("Tenant"),
                s => s.WithScopeProperty("Region"),
                s => s.WithScopeProperty("Tenant", "acme")));

        await Assert.That(failure!.Message).Contains("but Any-order group 2 did not match", StringComparison.Ordinal);
        await Assert.That(failure.Message).Contains(
            "[3] Scope Tenant = acme" + Environment.NewLine + TenantLine + Environment.NewLine + LineFor("Region") + Environment.NewLine + Environment.NewLine + "Captured records",
            StringComparison.Ordinal);
        await Assert.That(failure.Message).Contains(TenantNote, StringComparison.Ordinal);
    }

    /// <summary>T07: a canceled <c>WillLog</c> wait lists the captured records as in v0.18.0, with the line and the
    /// note.</summary>
    [Test]
    public async Task WillLog_Canceled_ListsTheRecords_WithTheLineAndTheNote(CancellationToken cancellationToken)
    {
        cancellationToken.ThrowIfCancellationRequested();
        var collector = ScopedStrings();
        using CancellationTokenSource canceled = new();
        await canceled.CancelAsync();

        var failure = await CatchAsync(async () => await Assert.That(collector).WillLog(TimeSpan.FromSeconds(30), canceled.Token)
            .WithScopeProperty("Tenant").Once());

        await Assert.That(failure!.Message).Contains("but the wait was canceled with 0 record(s) matched" + Environment.NewLine + TenantLine, StringComparison.Ordinal);
        await Assert.That(failure.Message).Contains("Captured records (1 total):", StringComparison.Ordinal);
        await Assert.That(failure.Message).Contains(TenantNote, StringComparison.Ordinal);
    }

    /// <summary>T08: a pair scope that can be read only once is never read for the diagnosis (the matching may have used
    /// it up); the line and the note state only that the key is in the unread shape, true whatever the pair scope held,
    /// and <c>HasNotLogged</c> passes as before.</summary>
    [Test]
    public async Task OneShotPairScope_NeverRead_UnreadShapeStillNoted(CancellationToken cancellationToken)
    {
        cancellationToken.ThrowIfCancellationRequested();

        await Assert.That(OneShotAndStrings()).HasNotLogged().WithScopeProperty("Tenant", "acme");
        var failure = await CatchAsync(async () => await Assert.That(OneShotAndStrings()).HasLogged().WithScopeProperty("Tenant", "acme"));

        await Assert.That(failure!.Message).Contains("but 0 record(s) matched" + Environment.NewLine + TenantLine, StringComparison.Ordinal);
        await Assert.That(failure.Message).Contains(TenantNote, StringComparison.Ordinal);
    }

    /// <summary>T09: a long key is capped in the line, as in the note.</summary>
    [Test]
    public async Task LongKey_IsCappedInTheLineAndTheNote(CancellationToken cancellationToken)
    {
        cancellationToken.ThrowIfCancellationRequested();
        var key = new string('k', 5_000);
        var shown = new string('k', 2_000) + "... (3000 more characters)";
        var collector = ScopedStrings(key, "v");

        var failure = await CatchAsync(async () => await Assert.That(collector).HasLogged().WithScopeProperty(key));

        await Assert.That(failure!.Message).Contains("WithScopeProperty key \"" + shown + "\": 1 captured record(s)", StringComparison.Ordinal);
        await Assert.That(failure.Message).Contains("scope key \"" + shown + "\" is carried in", StringComparison.Ordinal);
    }

    /// <summary>T11: a passing assertion does no diagnosis: an unread scope shape is not read at all; a failing one reads
    /// it.</summary>
    [Test]
    public async Task PassingAssertions_NeverReadAnUnreadShape(CancellationToken cancellationToken)
    {
        cancellationToken.ThrowIfCancellationRequested();
        FakeLogCollector collector = new();
        FakeLogger logger = new(collector, "Category");
        CountingStringPairs scope = new("Tenant", "acme");
        using (logger.BeginScope(scope))
            DirectLog.Write(logger, "m");

        await Assert.That(collector).HasNotLogged().WithScopeProperty("Tenant");
        await Assert.That(collector).HasLogged().WithScopeProperty("Tenant").Never();
        var readsWhilePassing = scope.Reads;
        var failure = await CatchAsync(async () => await Assert.That(collector).HasLogged().WithScopeProperty("Tenant"));

        await Assert.That(readsWhilePassing).IsEqualTo(0);
        await Assert.That(failure!.Message).Contains("0 record(s) matched", StringComparison.Ordinal);

        // A failure reads it once, for its scope line; the diagnosis never reads a collection type of the test's own.
        await Assert.That(scope.Reads).IsEqualTo(1);
        await Assert.That(failure.Message).DoesNotContain("carry it in", StringComparison.Ordinal);
    }

    /// <summary>A pair scope of the test's own whose enumerator throws
    /// <see cref="NotSupportedException"/>, on a record the failure does not list, leaves the count failure of
    /// <c>HasLogged</c> as it is: the diagnosis does not read such a scope.</summary>
    [Test]
    public async Task HasLogged_ScopeWhoseEnumeratorThrows_KeepsTheCountFailure(CancellationToken cancellationToken)
    {
        cancellationToken.ThrowIfCancellationRequested();
        var collector = ThrowingScopeFirst();

        var failure = await CatchAsync(async () => await Assert.That(collector).HasLogged().AtLevel(LogLevel.Error).WithScopeProperty("Tenant").Once());

        await Assert.That(failure!.Message).Contains("but 0 record(s) matched" + Environment.NewLine + Environment.NewLine, StringComparison.Ordinal);
    }

    /// <summary>The same scope leaves the failure of a canceled <c>WillLog</c> wait as it is.</summary>
    [Test]
    public async Task WillLog_Canceled_ScopeWhoseEnumeratorThrows_KeepsTheFailure(CancellationToken cancellationToken)
    {
        cancellationToken.ThrowIfCancellationRequested();
        var collector = ThrowingScopeFirst();
        using CancellationTokenSource canceled = new();
        await canceled.CancelAsync();

        var failure = await CatchAsync(async () => await Assert.That(collector).WillLog(TimeSpan.FromSeconds(30), canceled.Token)
            .AtLevel(LogLevel.Error).WithScopeProperty("Tenant"));

        await Assert.That(failure!.Message).Contains("but the wait was canceled with 0 record(s) matched", StringComparison.Ordinal);
    }

    /// <summary>The same scope leaves the step failure of <c>HasLoggedSequence</c> as it is.</summary>
    [Test]
    public async Task HasLoggedSequence_ScopeWhoseEnumeratorThrows_KeepsTheStepFailure(CancellationToken cancellationToken)
    {
        cancellationToken.ThrowIfCancellationRequested();
        var collector = ThrowingScopeFirst();

        var failure = await CatchAsync(async () => await Assert.That(collector).HasLoggedSequence().AtLevel(LogLevel.Error).WithScopeProperty("Tenant"));

        await Assert.That(failure!.Message).Contains("but Step 1 did not match", StringComparison.Ordinal);
    }

    /// <summary>T24: a record that carries the key as a pair too fails for another reason (its level); the line and the
    /// note say where the key is and that a record may carry it as a pair as well, and the exporters are described as a
    /// fact, not as the reason of the failure.</summary>
    [Test]
    public async Task HasLogged_KeyAlsoCarriedAsAPair_LineAndNoteImplyNoCause(CancellationToken cancellationToken)
    {
        cancellationToken.ThrowIfCancellationRequested();
        FakeLogCollector collector = new();
        FakeLogger logger = new(collector, "Category");
        using (logger.BeginScope(new Dictionary<string, object?>(StringComparer.Ordinal) { ["Tenant"] = "acme" }))
        using (logger.BeginScope(new Dictionary<string, string>(StringComparer.Ordinal) { ["Tenant"] = "acme" }))
            DirectLog.Write(logger, "m");

        var failure = await CatchAsync(async () => await Assert.That(collector).HasLogged().AtLevel(LogLevel.Error).WithScopeProperty("Tenant", "acme"));

        await Assert.That(failure!.Message).Contains("but 0 record(s) matched" + Environment.NewLine + TenantLine, StringComparison.Ordinal);
        await Assert.That(failure.Message).Contains(TenantNote, StringComparison.Ordinal);
        await Assert.That(failure.Message).DoesNotContain("would pass in a test", StringComparison.Ordinal);
    }

    /// <summary>A <c>FrozenDictionary</c> scope is named by its public type, not by the type behind it at run time, in
    /// the line and in the note.</summary>
    [Test]
    public async Task HasLogged_FrozenDictionaryScope_NamedByItsPublicType(CancellationToken cancellationToken)
    {
        cancellationToken.ThrowIfCancellationRequested();
        FakeLogCollector collector = new();
        FakeLogger logger = new(collector, "Category");
        var frozen = new Dictionary<string, string>(StringComparer.Ordinal) { ["Tenant"] = "acme" }.ToFrozenDictionary(StringComparer.Ordinal);
        using (logger.BeginScope(frozen))
            DirectLog.Write(logger, "m");

        var failure = await CatchAsync(async () => await Assert.That(collector).HasLogged().WithScopeProperty("Tenant"));

        await Assert.That(failure!.Message).Contains(
            "1 captured record(s) carry it in a scope of type FrozenDictionary<string, string>, which WithScopeProperty does not read;", StringComparison.Ordinal);
        await Assert.That(failure.Message).Contains(
            "scope key \"Tenant\" is carried in FrozenDictionary<string, string>, which WithScopeProperty does not read;", StringComparison.Ordinal);
    }

    /// <summary>T21/T21b: an unread shape whose key's <c>ToString()</c> throws, in a <c>Dictionary</c> or a
    /// <c>Hashtable</c> on a record the failure does not list, leaves the failure of v0.18.0 as it is: the diagnosis
    /// compares string keys only and never formats a key.</summary>
    [Test]
    public async Task HasLogged_UnreadShapeWithThrowingKeyText_KeepsTheFailure(CancellationToken cancellationToken)
    {
        cancellationToken.ThrowIfCancellationRequested();
        var inDictionary = FirstThenPlain(new Dictionary<BadKey, string> { [new BadKey()] = "x" });
        var inHashtable = FirstThenPlain(new Hashtable { [new BadKey()] = "x" });

        var dictionaryFailure = await CatchAsync(async () => await Assert.That(inDictionary).HasLogged().WithScopeProperty("Tenant"));
        var hashtableFailure = await CatchAsync(async () => await Assert.That(inHashtable).HasLogged().WithScopeProperty("Tenant"));

        await Assert.That(dictionaryFailure!.Message).Contains("but 0 record(s) matched" + Environment.NewLine + Environment.NewLine, StringComparison.Ordinal);
        await Assert.That(hashtableFailure!.Message).Contains("but 0 record(s) matched" + Environment.NewLine + Environment.NewLine, StringComparison.Ordinal);
    }

    /// <summary>T22: the scope that <c>ActivityTrackingOptions</c> of a logger factory adds to every record (a pair scope
    /// the diagnosis does not read) does not hide the note or the line.</summary>
    [Test]
    public async Task ActivityTrackingScope_KeepsTheNoteAndTheLine(CancellationToken cancellationToken)
    {
        cancellationToken.ThrowIfCancellationRequested();
        FakeLogCollector collector = new();
        using (var factory = LoggerFactory.Create(builder =>
        {
            builder.Configure(options => options.ActivityTrackingOptions = ActivityTrackingOptions.SpanId | ActivityTrackingOptions.TraceId);
            builder.AddProvider(new FakeLoggerProvider(collector));
        }))
        {
            var logger = factory.CreateLogger("Category");
            using var activity = new Activity("request");
            _ = activity.Start();
            using (logger.BeginScope(new Dictionary<string, string>(StringComparer.Ordinal) { ["Tenant"] = "acme" }))
                DirectLog.Write(logger, "m");
        }

        var failure = await CatchAsync(async () => await Assert.That(collector).HasLogged().WithScopeProperty("Tenant"));

        await Assert.That(failure!.Message).Contains("SpanId=", StringComparison.Ordinal);
        await Assert.That(failure.Message).Contains(TenantLine, StringComparison.Ordinal);
        await Assert.That(failure.Message).Contains(TenantNote, StringComparison.Ordinal);
    }

    /// <summary>A pair scope of another library (as ASP.NET Core's request scope is), never read by the diagnosis, does
    /// not hide the note or the line either.</summary>
    [Test]
    public async Task HostLikePairScope_KeepsTheNoteAndTheLine(CancellationToken cancellationToken)
    {
        cancellationToken.ThrowIfCancellationRequested();
        FakeLogCollector collector = new();
        FakeLogger logger = new(collector, "Category");
        using (logger.BeginScope(new RequestScope()))
        using (logger.BeginScope(new Dictionary<string, string>(StringComparer.Ordinal) { ["Tenant"] = "acme" }))
            DirectLog.Write(logger, "m");

        var failure = await CatchAsync(async () => await Assert.That(collector).HasLogged().WithScopeProperty("Tenant"));

        await Assert.That(failure!.Message).Contains(TenantLine, StringComparison.Ordinal);
        await Assert.That(failure.Message).Contains(TenantNote, StringComparison.Ordinal);
    }

    /// <summary>Logs a record inside <paramref name="scope"/>, then 60 records without scopes, so the failure does not
    /// list the first.</summary>
    /// <param name="scope">The scope of the first record.</param>
    /// <returns>The collector.</returns>
    private static FakeLogCollector FirstThenPlain(object scope)
    {
        FakeLogCollector collector = new();
        FakeLogger logger = new(collector, "Category");
        using (logger.BeginScope(scope))
            DirectLog.Write(logger, "first");
        for (var i = 0; i < 60; i++)
            DirectLog.Write(logger, "m");
        return collector;
    }

    /// <summary>Logs a record inside a pair scope whose enumerator throws <see cref="NotSupportedException"/>, then 50
    /// records without scopes, so the failure lists only those 50 (its scope line never reads the first).</summary>
    /// <returns>The collector.</returns>
    private static FakeLogCollector ThrowingScopeFirst()
    {
        FakeLogCollector collector = new();
        FakeLogger logger = new(collector, "Category");
        using (logger.BeginScope(new ThrowingPairs()))
            DirectLog.Write(logger, "first");
        for (var i = 0; i < 50; i++)
            DirectLog.Write(logger, "m");
        return collector;
    }

    /// <summary>A pair scope that can be read only once, holding the key: the outcomes of v0.18.0 (the matching reads
    /// it first).</summary>
    [Test]
    public async Task OneShotPairScopeWithTheKey_OutcomesAsBefore(CancellationToken cancellationToken)
    {
        cancellationToken.ThrowIfCancellationRequested();

        var absent = await CatchAsync(async () => await Assert.That(OneShotScoped()).HasNotLogged().WithScopeProperty("Token"));
        await Assert.That(OneShotScoped()).HasLogged().WithScopeProperty("Token").Once();
        await Assert.That(OneShotScoped()).HasLoggedSequence().WithScopeProperty("Token");

        await Assert.That(absent!.Message).Contains("1 record(s) matched", StringComparison.Ordinal);
    }

    /// <summary>Records that carry the key in unread shapes of different types are counted per type.</summary>
    [Test]
    public async Task HasLogged_KeyInUnreadShapesOfTwoTypes_CountsEachType(CancellationToken cancellationToken)
    {
        cancellationToken.ThrowIfCancellationRequested();
        FakeLogCollector collector = new();
        FakeLogger logger = new(collector, "Category");
        using (logger.BeginScope(new Dictionary<string, string>(StringComparer.Ordinal) { ["Tenant"] = "acme" }))
            DirectLog.Write(logger, "first");
        using (logger.BeginScope(new Hashtable(StringComparer.Ordinal) { ["Tenant"] = "acme" }))
            DirectLog.Write(logger, "second");
        using (logger.BeginScope(new Dictionary<string, string>(StringComparer.Ordinal) { ["Tenant"] = "acme" }))
            DirectLog.Write(logger, "third");

        var failure = await CatchAsync(async () => await Assert.That(collector).HasLogged().WithScopeProperty("Tenant"));

        await Assert.That(failure!.Message).Contains(
            "WithScopeProperty key \"Tenant\": 3 captured record(s) carry it in scopes of types WithScopeProperty does not read (2 in Dictionary<string, string>, 1 in Hashtable); a record may also carry it as a pair.",
            StringComparison.Ordinal);
    }

    /// <summary>Two generic dictionaries of different types are named with their type arguments and counted apart, in
    /// the line, in the note under each record, and by <c>GetScopeValue</c>.</summary>
    [Test]
    public async Task HasLogged_KeyInTwoGenericDictionaryTypes_NamesAndCountsEachType(CancellationToken cancellationToken)
    {
        cancellationToken.ThrowIfCancellationRequested();
        FakeLogCollector collector = new();
        FakeLogger logger = new(collector, "Category");
        using (logger.BeginScope(new Dictionary<string, string>(StringComparer.Ordinal) { ["Tenant"] = "acme" }))
            DirectLog.Write(logger, "first");
        using (logger.BeginScope(new Dictionary<string, int>(StringComparer.Ordinal) { ["Tenant"] = 7 }))
            DirectLog.Write(logger, "second");

        var failure = await CatchAsync(async () => await Assert.That(collector).HasLogged().WithScopeProperty("Tenant"));
        var missing = await Assert.That(() => collector.LatestRecord.GetScopeValue<object>("Tenant")).Throws<KeyNotFoundException>();

        await Assert.That(failure!.Message).Contains(
            "2 captured record(s) carry it in scopes of types WithScopeProperty does not read (1 in Dictionary<string, string>, 1 in Dictionary<string, int>); a record may also carry it as a pair.",
            StringComparison.Ordinal);
        await Assert.That(failure.Message).Contains(TenantNote, StringComparison.Ordinal);
        await Assert.That(failure.Message).Contains(
            "scope key \"Tenant\" is carried in Dictionary<string, int>, which WithScopeProperty does not read; it may also be carried as a pair. Use Dictionary<string, object?>",
            StringComparison.Ordinal);
        await Assert.That(missing!.Message).Contains("a scope of type Dictionary<string, int> carries it", StringComparison.Ordinal);
    }

    /// <summary>T18: a record that carries the key in a <c>Hashtable</c> and a <c>Dictionary&lt;string, string&gt;</c>
    /// is noted with both types and counted once, under both together, so the line's counts add up to its total.</summary>
    [Test]
    public async Task HasLogged_KeyInTwoUnreadShapesOfOneRecord_NamesBoth_CountsOnce(CancellationToken cancellationToken)
    {
        cancellationToken.ThrowIfCancellationRequested();
        FakeLogCollector collector = new();
        FakeLogger logger = new(collector, "Category");
        using (logger.BeginScope(new Hashtable(StringComparer.Ordinal) { ["Tenant"] = "acme" }))
        using (logger.BeginScope(new Dictionary<string, string>(StringComparer.Ordinal) { ["Tenant"] = "acme" }))
            DirectLog.Write(logger, "both");
        using (logger.BeginScope(new Dictionary<string, string>(StringComparer.Ordinal) { ["Tenant"] = "acme" }))
            DirectLog.Write(logger, "one");

        var failure = await CatchAsync(async () => await Assert.That(collector).HasLogged().WithScopeProperty("Tenant"));

        await Assert.That(failure!.Message).Contains(
            "WithScopeProperty key \"Tenant\": 2 captured record(s) carry it in scopes of types WithScopeProperty does not read (1 in Hashtable and Dictionary<string, string>, 1 in Dictionary<string, string>); a record may also carry it as a pair.",
            StringComparison.Ordinal);
        await Assert.That(failure.Message).Contains(
            "scope key \"Tenant\" is carried in scopes of type Hashtable and Dictionary<string, string>, which WithScopeProperty does not read; it may also be carried as a pair. " + Suggest,
            StringComparison.Ordinal);
        await Assert.That(failure.Message).Contains(TenantNote, StringComparison.Ordinal);
    }

    /// <summary>Each scope key of the chain that records carry in an unread shape gets a line of its own, in chain order,
    /// a key checked twice once; a key no record carries so gets none.</summary>
    [Test]
    public async Task HasLogged_EveryScopeKeyInAnUnreadShape_LinePerKey(CancellationToken cancellationToken)
    {
        cancellationToken.ThrowIfCancellationRequested();
        FakeLogCollector collector = new();
        FakeLogger logger = new(collector, "Category");
        using (logger.BeginScope(new Dictionary<string, string>(StringComparer.Ordinal) { ["A"] = "1", ["B"] = "2" }))
            DirectLog.Write(logger, "m");

        var failure = await CatchAsync(async () => await Assert.That(collector).HasLogged()
            .WithScopeProperty("A").WithScopeProperty("C").WithScopeProperty("B", "2").WithScopeProperty("A", "1"));

        await Assert.That(failure!.Message).Contains(
            "but 0 record(s) matched" + Environment.NewLine + LineFor("A") + Environment.NewLine + LineFor("B") + Environment.NewLine,
            StringComparison.Ordinal);
        await Assert.That(failure.Message.Split("WithScopeProperty key \"A\":").Length).IsEqualTo(2);
        await Assert.That(failure.Message).DoesNotContain("WithScopeProperty key \"C\"", StringComparison.Ordinal);
    }

    /// <summary>A failure that names a <c>WithProperty</c> key no record of the matched definition carries stands in place
    /// of the count, so it gets the lines too, right after the explanation, on <c>HasLogged</c> when its count needs a
    /// match, on <c>WillLog</c> (when the wait times out, and when enough records matched) and on
    /// <c>HasLoggedSequence</c> (for the keys of the step that names it, every sub-step of an any-order group); a
    /// <c>HasLogged</c> count that admits zero (<c>Never()</c>) gets none, as <c>HasNotLogged</c> gets none, and a step
    /// without a scope key gets none either.</summary>
    [Test]
    public async Task UnreachablePropertyKey_AddsTheLines(CancellationToken cancellationToken)
    {
        const string Typo = "WithProperty key \"Typo\" is carried by none of the 2 record(s) of the matched definition ItemFailed#9 \"Item {ItemId} failed\" (their keys: ItemId)";
        var collector = ItemFailedInBothShapes();
        var clock = new ManualTimeProvider();
        var context = new AssertionContext<FakeLogCollector>(collector, new StringBuilder("Assert.That(collector)"));
        var timedOut = CatchAsync(async () => await new WillLogAssertion(context, TimeSpan.FromSeconds(5), clock, cancellationToken)
            .Matching(ItemFailed).WithProperty("Typo", "A-1").WithScopeProperty("Tenant"));
        await clock.WaitForTimerAsync(cancellationToken);
        clock.Advance(TimeSpan.FromSeconds(5));

        var counted = await CatchAsync(async () => await Assert.That(collector).HasLogged()
            .Matching(ItemFailed).WithProperty("Typo", "A-1").WithScopeProperty("Tenant"));
        var enough = await CatchAsync(async () => await Assert.That(collector).WillLog(TimeSpan.FromSeconds(30), cancellationToken)
            .Matching(ItemFailed).WithProperty("Typo", (string?)null).WithScopeProperty("Tenant"));
        var step = await CatchAsync(async () => await Assert.That(collector).HasLoggedSequence()
            .Matching(ItemFailed).WithProperty("Typo", "A-1").WithScopeProperty("Tenant"));
        var group = await CatchAsync(async () => await Assert.That(collector).HasLoggedSequence()
            .ThenAnyOrder(static s => s.Matching(ItemFailed).WithProperty("Typo", "A-1"), static s => s.WithScopeProperty("Tenant")));
        var otherStep = await CatchAsync(async () => await Assert.That(collector).HasLoggedSequence()
            .WithScopeProperty("Tenant").Then().Matching(ItemFailed).WithProperty("Typo", "A-1"));
        var absent = await CatchAsync(async () => await Assert.That(collector).HasNotLogged()
            .Matching(ItemFailed).WithProperty("Typo", "A-1").WithScopeProperty("Tenant"));
        var never = await CatchAsync(async () => await Assert.That(collector).HasLogged()
            .Matching(ItemFailed).WithProperty("Typo", "A-1").WithScopeProperty("Tenant").Never());

        await Assert.That((await timedOut)!.Message).Contains(
            "the wait timed out after 00:00:05: " + Typo + Environment.NewLine + TenantLine, StringComparison.Ordinal);
        foreach (var failure in new[] { counted, enough, step, group })
            await Assert.That(failure!.Message).Contains(Typo + Environment.NewLine + TenantLine, StringComparison.Ordinal);
        foreach (var failure in new[] { otherStep, absent, never })
        {
            await Assert.That(failure!.Message).Contains(Typo, StringComparison.Ordinal);
            await Assert.That(failure.Message).DoesNotContain("WithScopeProperty key", StringComparison.Ordinal);
        }
    }

    /// <summary>A <c>WillLog</c> chain whose levels all sit below the capture floor fails at once, as no record it matches
    /// can have been captured: a failure with too few matches, so it gets the line after the floor's explanation, as the
    /// count of <c>HasLogged</c> does.</summary>
    [Test]
    public async Task WillLog_BelowTheCaptureFloor_AddsTheLine(CancellationToken cancellationToken)
    {
        using var capture = LogCollectorBuilder.Create(LogLevel.Information);
        var logger = capture.CreateLogger("Category");
        using (logger.BeginScope(new Dictionary<string, string>(StringComparer.Ordinal) { ["Tenant"] = "acme" }))
            DirectLog.Write(logger, "m");

        var failure = await CatchAsync(async () => await Assert.That(capture.Collector).WillLog(TimeSpan.FromSeconds(30), cancellationToken)
            .AtLevel(LogLevel.Debug).WithScopeProperty("Tenant"));

        await Assert.That(failure!.Message).Contains(
            "so no such record was captured. Lower the capture floor (the minimum level passed to LogCollectorBuilder.Create, CreateTeed, AddFakeLogging or AddTeedFakeLogging) or assert at a captured level."
            + Environment.NewLine + TenantLine,
            StringComparison.Ordinal);
    }

    /// <summary>A <c>HasLogged</c> failure with too few matches whose levels sit below the capture floor keeps the floor's
    /// note in its headline, and the line follows it.</summary>
    [Test]
    public async Task HasLogged_BelowTheCaptureFloor_FloorNoteThenTheLine(CancellationToken cancellationToken)
    {
        cancellationToken.ThrowIfCancellationRequested();
        using var capture = LogCollectorBuilder.Create(LogLevel.Information);
        var logger = capture.CreateLogger("Category");
        using (logger.BeginScope(new Dictionary<string, string>(StringComparer.Ordinal) { ["Tenant"] = "acme" }))
            DirectLog.Write(logger, "m");

        var failure = await CatchAsync(async () => await Assert.That(capture.Collector).HasLogged()
            .AtLevel(LogLevel.Debug).WithScopeProperty("Tenant"));

        await Assert.That(failure!.Message).Contains(
            "but 0 record(s) matched: this assertion only matches records at level Debug or below, while the collector's capture floor is Information, so no such record was captured. Lower the capture floor (the minimum level passed to LogCollectorBuilder.Create, CreateTeed, AddFakeLogging or AddTeedFakeLogging) or assert at a captured level."
            + Environment.NewLine + TenantLine,
            StringComparison.Ordinal);
    }

    /// <summary>Two records that carry the key in the same scope types, in another scope order, are counted as one set,
    /// named in the order of the first.</summary>
    [Test]
    public async Task HasLogged_SameTypesInAnotherScopeOrder_CountedAsOneSet(CancellationToken cancellationToken)
    {
        cancellationToken.ThrowIfCancellationRequested();
        Hashtable table = new(StringComparer.Ordinal) { ["Tenant"] = "acme" };
        Dictionary<string, string> strings = new(StringComparer.Ordinal) { ["Tenant"] = "acme" };
        FakeLogCollector collector = new();
        FakeLogger logger = new(collector, "Category");
        using (logger.BeginScope(table))
        using (logger.BeginScope(strings))
            DirectLog.Write(logger, "first");
        using (logger.BeginScope(strings))
        using (logger.BeginScope(table))
            DirectLog.Write(logger, "second");

        var failure = await CatchAsync(async () => await Assert.That(collector).HasLogged().WithScopeProperty("Tenant"));

        await Assert.That(failure!.Message).Contains(
            "WithScopeProperty key \"Tenant\": 2 captured record(s) carry it in scopes of type Hashtable and Dictionary<string, string>, which WithScopeProperty does not read;",
            StringComparison.Ordinal);
    }

    /// <summary>A <c>WithScopeProperty</c> inside <c>MatchingAny(...)</c> or <c>Not(...)</c> gets no line and no note:
    /// only the scope checks of the chain itself, and of <c>All(...)</c> / <c>MatchingAll(...)</c> in it, do.</summary>
    [Test]
    public async Task ScopeCheckInsideMatchingAnyOrNot_GetsNoLineAndNoNote(CancellationToken cancellationToken)
    {
        cancellationToken.ThrowIfCancellationRequested();
        var collector = ScopedStrings();

        var any = await CatchAsync(async () => await Assert.That(collector).HasLogged()
            .MatchingAny(LogFilter.WithScopeProperty("Tenant"), LogFilter.WithScopeProperty("TenantId")));
        var not = await CatchAsync(async () => await Assert.That(collector).HasLogged()
            .AtLevel(LogLevel.Error).Not(LogFilter.WithScopeProperty("Tenant")));

        foreach (var failure in new[] { any, not })
        {
            await Assert.That(failure!.Message).Contains("but 0 record(s) matched", StringComparison.Ordinal);
            await Assert.That(failure.Message).DoesNotContain("WithScopeProperty key", StringComparison.Ordinal);
            await Assert.That(failure.Message).DoesNotContain("carried in", StringComparison.Ordinal);
        }
    }

    /// <summary>A scope that is an array of pointers, which throws <see cref="NotSupportedException"/> when it is
    /// enumerated, is not a shape the lines read: there is no line, and nothing throws.</summary>
    [Test]
    public async Task ArrayOfPointersScope_NotReadForTheLines(CancellationToken cancellationToken)
    {
        cancellationToken.ThrowIfCancellationRequested();
        FakeLogCollector collector = new();
        FakeLogger logger = new(collector, "Category");
        using (logger.BeginScope(Array.CreateInstance(typeof(int).MakePointerType(), 1)))
            DirectLog.Write(logger, "m");

        var lines = ScopePropertyShapeCheck.Describe([LogFilter.WithScopeProperty("Tenant")], collector.GetSnapshot());

        await Assert.That(lines).IsNull();
    }

    /// <summary>A key carried in an array of more than one dimension is named in the line and the note.</summary>
    [Test]
    public async Task HasLogged_KeyInAMultidimensionalArray_NamedInTheLineAndTheNote(CancellationToken cancellationToken)
    {
        cancellationToken.ThrowIfCancellationRequested();
        var square = Array.CreateInstance(typeof(KeyValuePair<string, string>), 1, 1);
        square.SetValue(new KeyValuePair<string, string>("Tenant", "acme"), 0, 0);
        FakeLogCollector collector = new();
        FakeLogger logger = new(collector, "Category");
        using (logger.BeginScope(square))
            DirectLog.Write(logger, "m");

        var failure = await CatchAsync(async () => await Assert.That(collector).HasLogged().WithScopeProperty("Tenant"));

        await Assert.That(failure!.Message).Contains(
            "WithScopeProperty key \"Tenant\": 1 captured record(s) carry it in a scope of type KeyValuePair<string, string>[,], which WithScopeProperty does not read;",
            StringComparison.Ordinal);
        await Assert.That(failure.Message).Contains(
            "scope key \"Tenant\" is carried in KeyValuePair<string, string>[,], which WithScopeProperty does not read;", StringComparison.Ordinal);
    }

    /// <summary>A conjunction passed to <c>WithFilter</c> is searched for its scope-property check as well.</summary>
    [Test]
    public async Task HasLogged_UnreadShapeInsideConjunction_AddsTheLine(CancellationToken cancellationToken)
    {
        cancellationToken.ThrowIfCancellationRequested();
        var collector = ScopedStrings();

        var failure = await CatchAsync(async () => await Assert.That(collector).HasLogged()
            .WithFilter(LogFilter.All(LogFilter.All(LogFilter.WithScopeProperty("Tenant", "acme")), LogFilter.Containing("m", StringComparison.Ordinal)))
            .Once());

        await Assert.That(failure!.Message).Contains(TenantLine, StringComparison.Ordinal);
    }

    /// <summary>Inside <c>Assert.Multiple()</c> the failure is recorded and <c>GetMatch()</c> names it, with the line.</summary>
    [Test]
    public async Task AssertMultiple_GetMatchNamesTheFailure(CancellationToken cancellationToken)
    {
        cancellationToken.ThrowIfCancellationRequested();
        var collector = ScopedStrings();
        InvalidOperationException? thrown = null;

        var reported = await CatchAsync(async () =>
        {
            using (Assert.Multiple())
            {
                try
                {
                    _ = await Assert.That(collector).HasLogged().WithScopeProperty("Tenant").Once().GetMatch();
                }
                catch (InvalidOperationException exception)
                {
                    thrown = exception;
                }
            }
        });

        await Assert.That(thrown!.Message).Contains(TenantLine, StringComparison.Ordinal);
        await Assert.That(reported!.Message).Contains(TenantLine, StringComparison.Ordinal);
    }

    /// <summary>An endless pair scope without the key makes <c>HasLogged</c> throw at the pair limit, as in v0.18.0.</summary>
    [Test]
    public async Task HasLogged_EndlessPairScopeWithoutTheKey_ThrowsAtThePairLimit(CancellationToken cancellationToken)
    {
        cancellationToken.ThrowIfCancellationRequested();
        FakeLogCollector collector = new();
        FakeLogger logger = new(collector, "Category");
        using (logger.BeginScope(Endless()))
            DirectLog.Write(logger, "m");

        var unended = await Assert.That(async () => await Assert.That(collector).HasLogged().WithScopeProperty("Tenant"))
            .Throws<InvalidOperationException>();

        await Assert.That(unended!.Message)
            .StartsWith("WithScopeProperty found no matching pair with the key \"Tenant\" in the first 1,000,000 pairs", StringComparison.Ordinal);
    }

    /// <summary>On a record the rest of the chain rejects, an endless pair scope is never read for the diagnosis, so it
    /// never hangs; the record's unread shape is noted, on <c>HasLogged</c> and a canceled <c>WillLog</c>.</summary>
    [Test]
    public async Task EndlessPairScopeOnARejectedRecord_NeverRead_UnreadShapeNoted(CancellationToken cancellationToken)
    {
        cancellationToken.ThrowIfCancellationRequested();
        var collector = EndlessAndStringsScoped();
        using CancellationTokenSource canceled = new();
        await canceled.CancelAsync();

        var logged = await CatchAsync(async () => await Assert.That(collector).HasLogged().AtLevel(LogLevel.Error).WithScopeProperty("Tenant"));
        var waited = await CatchAsync(async () => await Assert.That(collector).WillLog(TimeSpan.FromSeconds(30), canceled.Token)
            .AtLevel(LogLevel.Error).WithScopeProperty("Tenant"));

        await Assert.That(logged!.Message).Contains("0 record(s) matched", StringComparison.Ordinal);
        await Assert.That(waited!.Message).Contains("the wait was canceled with 0 record(s) matched", StringComparison.Ordinal);
        foreach (var message in new[] { logged.Message, waited.Message })
            await Assert.That(message).Contains(TenantNote, StringComparison.Ordinal);
    }

    /// <summary>An endless pair scope on a record before the failed step: the sequence fails with its own step failure.</summary>
    [Test]
    public async Task HasLoggedSequence_EndlessPairScopeBeforeTheFailedStep_KeepsTheStepFailure(CancellationToken cancellationToken)
    {
        cancellationToken.ThrowIfCancellationRequested();
        FakeLogCollector collector = new();
        FakeLogger logger = new(collector, "Category");
        using (logger.BeginScope(Endless()))
            DirectLog.Write(logger, "start");
        DirectLog.Write(logger, "next");

        var failure = await CatchAsync(async () => await Assert.That(collector).HasLoggedSequence()
            .Containing("start", StringComparison.Ordinal)
            .Then().ContainingAnywhere("absent", StringComparison.Ordinal).WithScopeProperty("Tenant"));

        await Assert.That(failure!.Message).Contains("Step 2 did not match", StringComparison.Ordinal);
    }

    /// <summary>The key is found in an unread shape wherever it is, also after the 20 entries a failure shows.</summary>
    [Test]
    public async Task HasLogged_KeyAfterTwentyEntriesOfAnUnreadShape_NamesTheShape(CancellationToken cancellationToken)
    {
        cancellationToken.ThrowIfCancellationRequested();
        Dictionary<string, string> scope = new(StringComparer.Ordinal);
        for (var i = 0; i < 20; i++)
            scope["k" + i.ToString(CultureInfo.InvariantCulture)] = "x";
        scope["Tenant"] = "acme";
        FakeLogCollector collector = new();
        FakeLogger logger = new(collector, "Category");
        using (logger.BeginScope(scope))
            DirectLog.Write(logger, "m");

        var failure = await CatchAsync(async () => await Assert.That(collector).HasLogged().WithScopeProperty("Tenant"));

        await Assert.That(failure!.Message).Contains(TenantLine, StringComparison.Ordinal);
        await Assert.That(failure.Message).Contains(TenantNote, StringComparison.Ordinal);
    }

    /// <summary>Logs <c>done</c> inside <paramref name="scope"/>, then <c>start</c>: the wrong order for a sequence that
    /// expects <c>start</c> first.</summary>
    /// <param name="scope">The scope of the <c>done</c> record.</param>
    /// <returns>The collector.</returns>
    private static FakeLogCollector InOrder(object scope)
    {
        FakeLogCollector collector = new();
        FakeLogger logger = new(collector, "Category");
        using (logger.BeginScope(scope))
            DirectLog.Write(logger, "done");
        DirectLog.Write(logger, "start");
        return collector;
    }

    /// <summary>Logs one record inside a pair scope that can be read only once, holding <c>Token</c>.</summary>
    /// <returns>The collector.</returns>
    private static FakeLogCollector OneShotScoped()
    {
        FakeLogCollector collector = new();
        FakeLogger logger = new(collector, "Category");
        using (logger.BeginScope(new OneShot("Token", "t")))
            DirectLog.Write(logger, "m");
        return collector;
    }

    /// <summary>Logs one record inside a pair scope that can be read only once, holding <c>Tenant=x</c>, and a
    /// <c>Dictionary&lt;string, string&gt;</c> scope holding <c>Tenant=acme</c>.</summary>
    /// <returns>The collector.</returns>
    private static FakeLogCollector OneShotAndStrings()
    {
        FakeLogCollector collector = new();
        FakeLogger logger = new(collector, "Category");
        using (logger.BeginScope(new OneShot("Tenant", "x")))
        using (logger.BeginScope(new Dictionary<string, string>(StringComparer.Ordinal) { ["Tenant"] = "acme" }))
            DirectLog.Write(logger, "m");
        return collector;
    }

    /// <summary>Logs one information record inside an endless pair scope without <c>Tenant</c> and a
    /// <c>Dictionary&lt;string, string&gt;</c> scope with it.</summary>
    /// <returns>The collector.</returns>
    private static FakeLogCollector EndlessAndStringsScoped()
    {
        FakeLogCollector collector = new();
        FakeLogger logger = new(collector, "Category");
        using (logger.BeginScope(Endless()))
        using (logger.BeginScope(new Dictionary<string, string>(StringComparer.Ordinal) { ["Tenant"] = "acme" }))
            DirectLog.Write(logger, "m");
        return collector;
    }

    /// <summary>Returns pairs without end, none with the key <c>Tenant</c>.</summary>
    /// <returns>The pairs.</returns>
    private static IEnumerable<KeyValuePair<string, object?>> Endless()
    {
        for (var i = 0; i < int.MaxValue; i++)
            yield return new("k" + i.ToString(CultureInfo.InvariantCulture), "x");
    }

    /// <summary>Returns a failed assertion, or <see langword="null"/> when it passed.</summary>
    /// <param name="action">The assertion.</param>
    /// <returns>The exception.</returns>
    private static async Task<AssertionException?> CatchAsync(Func<Task> action)
    {
        try
        {
            await action();
            return null;
        }
        catch (AssertionException exception)
        {
            return exception;
        }
    }

    /// <summary>A scope of pairs that can be read only once: each read takes what is left.</summary>
    /// <param name="key">The key of its one pair.</param>
    /// <param name="value">The value of its one pair.</param>
    private sealed class OneShot(string key, object? value) : IEnumerable<KeyValuePair<string, object?>>
    {
        /// <summary>The pairs not read yet.</summary>
        private readonly Queue<KeyValuePair<string, object?>> _left = new([new(key, value)]);

        /// <inheritdoc/>
        public IEnumerator<KeyValuePair<string, object?>> GetEnumerator()
        {
            while (_left.TryDequeue(out var pair))
                yield return pair;
        }

        /// <inheritdoc/>
        IEnumerator IEnumerable.GetEnumerator() => GetEnumerator();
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

    /// <summary>A pair scope of another library's own type, like ASP.NET Core's request scope.</summary>
    private sealed class RequestScope : IReadOnlyList<KeyValuePair<string, object?>>
    {
        /// <inheritdoc/>
        public int Count => 1;

        /// <inheritdoc/>
        public KeyValuePair<string, object?> this[int index] => new("RequestId", "r1");

        /// <inheritdoc/>
        public IEnumerator<KeyValuePair<string, object?>> GetEnumerator()
        {
            yield return this[0];
        }

        /// <inheritdoc/>
        IEnumerator IEnumerable.GetEnumerator() => GetEnumerator();
    }

    /// <summary>A materialized pair scope whose enumerator throws <see cref="NotSupportedException"/>.</summary>
    private sealed class ThrowingPairs : IReadOnlyCollection<KeyValuePair<string, object?>>
    {
        /// <inheritdoc/>
        public int Count => 1;

        /// <inheritdoc/>
        public IEnumerator<KeyValuePair<string, object?>> GetEnumerator() => throw new NotSupportedException("no enumeration");

        /// <inheritdoc/>
        IEnumerator IEnumerable.GetEnumerator() => GetEnumerator();
    }

    /// <summary>A key/value scope of text pairs, a shape <c>WithScopeProperty</c> does not read, that counts how often it
    /// is read.</summary>
    /// <param name="key">The key of its one pair.</param>
    /// <param name="value">The value of its one pair.</param>
    private sealed class CountingStringPairs(string key, string value) : IReadOnlyCollection<KeyValuePair<string, string?>>
    {
        /// <summary>The pairs.</summary>
        private readonly KeyValuePair<string, string?>[] _pairs = [new(key, value)];

        /// <summary>Gets how many times the pairs were read.</summary>
        public int Reads { get; private set; }

        /// <inheritdoc/>
        public int Count => _pairs.Length;

        /// <inheritdoc/>
        public IEnumerator<KeyValuePair<string, string?>> GetEnumerator()
        {
            Reads++;
            return _pairs.AsEnumerable().GetEnumerator();
        }

        /// <inheritdoc/>
        IEnumerator IEnumerable.GetEnumerator() => GetEnumerator();
    }
}
