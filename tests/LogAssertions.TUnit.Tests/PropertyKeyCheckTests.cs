using System;
using System.Collections.Generic;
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
/// Pins the property-key check (v0.18.0): a chain that matches definitions and checks a property fails when the collector
/// holds records of those definitions and none of them carries the property's key. The check rests on the records: no
/// records of the definitions, no check; a definition whose records can carry different keys is never checked.
/// </summary>
[Category("Smoke")]
[Timeout(10_000)]
internal sealed class PropertyKeyCheckTests
{
    /// <summary>The definition of <c>Item {ItemId} failed</c>, with a fixed key set.</summary>
    private static readonly LogDefinition ItemFailed = Define(9, "ItemFailed", LogLevel.Warning, "Item {ItemId} failed", "ItemId");

    /// <summary>The definition of <c>Cycle {CycleNumber} started</c>, with a fixed key set.</summary>
    private static readonly LogDefinition CycleStarted = Define(50, "CycleStarted", LogLevel.Information, "Cycle {CycleNumber} started", "CycleNumber");

    /// <summary>The definition of <c>Started processing</c>, with a fixed key set and no placeholders.</summary>
    private static readonly LogDefinition StartedProcessing = Define(3, "StartedProcessing", LogLevel.Information, "Started processing");

    /// <summary>A state that is not a key/value list.</summary>
    private static readonly object CustomState = new();

    /// <summary>The failure for the key <c>Typo</c> on one record of <see cref="ItemFailed"/>.</summary>
    private const string TypoOnItemFailed =
        "WithProperty key \"Typo\" is carried by none of the 1 record(s) of the matched definition ItemFailed#9 \"Item {ItemId} failed\" "
        + "(their keys: ItemId)";

    /// <summary>Creates a definition whose records share their keys.</summary>
    /// <param name="id">The numeric event ID.</param>
    /// <param name="name">The event name.</param>
    /// <param name="level">The level.</param>
    /// <param name="template">The template.</param>
    /// <param name="names">The placeholder names.</param>
    /// <returns>The definition.</returns>
    private static LogDefinition Define(int id, string name, LogLevel level, string template, params string[] names)
        => LogDefinition.Create(new EventId(id, name), level, template, names);

    /// <summary>A collector with one record of <see cref="ItemFailed"/>.</summary>
    /// <returns>The collector.</returns>
    private static FakeLogCollector OneItemFailed()
    {
        FakeLogCollector collector = new();
        TestLogMessages.ItemFailed(new FakeLogger(collector), "A-1");
        return collector;
    }

    /// <summary>Runs <paramref name="run"/> and returns the <see cref="AssertionException"/> it threw, or
    /// <see langword="null"/>.</summary>
    /// <param name="run">The assertion.</param>
    /// <returns>The exception, or <see langword="null"/>.</returns>
    private static async Task<AssertionException?> CatchAsync(Func<Task> run)
    {
        try
        {
            await run();
            return null;
        }
        catch (AssertionException exception)
        {
            return exception;
        }
    }

    /// <summary>With a record of the definition, a key it does not carry fails with the evidence, with every WithProperty
    /// overload, either order of the chain, a count that admits zero, and the shorthand entry points.</summary>
    [Test]
    public async Task HasLogged_KeyNoRecordCarries_FailsWithTheEvidence(CancellationToken cancellationToken)
    {
        cancellationToken.ThrowIfCancellationRequested();
        var collector = OneItemFailed();
        Func<Task>[] chains =
        [
            async () => await Assert.That(collector).HasLogged().Matching(ItemFailed).WithProperty("Typo", "A-1"),
            async () => await Assert.That(collector).HasLogged().Matching(ItemFailed).WithProperty("Typo", static value => value is null),
            async () => await Assert.That(collector).HasLogged().Matching(ItemFailed).WithProperty("Typo", 1),
            async () => await Assert.That(collector).HasLogged().Matching(ItemFailed).WithProperty<int>("Typo", static value => value > 0),
            async () => await Assert.That(collector).HasLogged().WithProperty("Typo", "A-1").Matching(ItemFailed),
            async () => await Assert.That(collector).HasLogged().Matching(ItemFailed).WithProperty("Typo", (string?)null).Never(),
            async () => await Assert.That(collector).HasLogged().Matching(ItemFailed).WithProperty("Typo", "A-1").Exactly(0),
            async () => await Assert.That(collector).HasLogged().Matching(ItemFailed).WithProperty("Typo", "A-1").AtMost(1),
            async () => await Assert.That(collector).HasLoggedAtMost(1).Matching(ItemFailed).WithProperty("Typo", "A-1"),
            async () => await Assert.That(collector).HasLoggedNothing().Matching(ItemFailed).WithProperty("Typo", "A-1"),
            async () => await Assert.That(collector).HasNotLogged().Matching(ItemFailed).WithProperty("@ItemId", "A-1"),
        ];

        foreach (var chain in chains)
        {
            var exception = await CatchAsync(chain);
            await Assert.That(exception).IsNotNull();
            await Assert.That(exception!.Message).Contains("is carried by none of the 1 record(s) of the matched definition ItemFailed#9", StringComparison.Ordinal);
        }

        await Assert.That((await CatchAsync(chains[0]))!.Message).Contains(TypoOnItemFailed, StringComparison.Ordinal);
    }

    /// <summary>A HasNotLogged chain with a key no record carries fails instead of passing for no reason; with the right
    /// key it passes or fails on the records; the template's own key is carried, so it is no typo.</summary>
    [Test]
    public async Task HasNotLogged_KeyNoRecordCarries_FailsInsteadOfPassing(CancellationToken cancellationToken)
    {
        cancellationToken.ThrowIfCancellationRequested();
        var collector = OneItemFailed();

        var exception = await CatchAsync(async () => await Assert.That(collector).HasNotLogged().Matching(ItemFailed).WithProperty("Typo", "B-2"));

        await Assert.That(exception!.Message).Contains(TypoOnItemFailed, StringComparison.Ordinal);
        await Assert.That(collector).HasNotLogged().Matching(ItemFailed).WithProperty("ItemId", "B-2");
        await Assert.That(collector).HasLogged().Matching(ItemFailed).WithProperty("{OriginalFormat}", "Item {ItemId} failed").Once();
        await Assert.That(await CatchAsync(async () => await Assert.That(collector).HasNotLogged().Matching(ItemFailed).WithProperty("ItemId", "A-1")))
            .IsNotNull();
    }

    /// <summary>No record of the definition, no check: the evidence is the records, so a chain that matches nothing yet
    /// counts as before.</summary>
    [Test]
    public async Task NoRecordsOfTheDefinition_NoCheck(CancellationToken cancellationToken)
    {
        cancellationToken.ThrowIfCancellationRequested();
        FakeLogCollector collector = new();
        FakeLogger logger = new(collector);
        TestLogMessages.CycleStarted(logger, 1);

        await Assert.That(collector).HasNotLogged().Matching(ItemFailed).WithProperty("Typo", "A-1");
        var exception = await CatchAsync(async () => await Assert.That(collector).HasLogged().Matching(ItemFailed).WithProperty("Typo", "A-1"));
        await Assert.That(exception!.Message).Contains("0 record(s) matched", StringComparison.Ordinal);
        await Assert.That(exception.Message).DoesNotContain("is carried by none", StringComparison.Ordinal);
    }

    /// <summary>Records of the definition that carry an extra key (as an enricher adds one) carry it, so the key is no
    /// typo; a key that only some records carry is carried.</summary>
    [Test]
    public async Task KeysTheRecordsCarry_AreNoTypo(CancellationToken cancellationToken)
    {
        cancellationToken.ThrowIfCancellationRequested();
        FakeLogCollector collector = new();
        FakeLogger logger = new(collector);
        WriteItemFailed(logger, "A-1", ("env", "test"));
        WriteItemFailed(logger, "A-2");

        await Assert.That(collector).HasLogged().Matching(ItemFailed).WithProperty("env", "test").Once();
        await Assert.That(collector).HasNotLogged().Matching(ItemFailed).WithProperty("env", "prod");
        var exception = await CatchAsync(async () => await Assert.That(collector).HasNotLogged().Matching(ItemFailed).WithProperty("region", "eu"));
        await Assert.That(exception!.Message).Contains(
            "WithProperty key \"region\" is carried by none of the 2 record(s) of the matched definition ItemFailed#9 \"Item {ItemId} failed\" (their keys: ItemId, env)",
            StringComparison.Ordinal);
    }

    /// <summary>WillLog checks when its wait ends, on the records held then: an earlier record without the key does not
    /// end a wait that a later record passes, a typo costs the timeout and the failure names both, a check that accepts a
    /// missing value fails at the first record, and a collector cleared mid-wait waits on instead of deciding on the
    /// records left.</summary>
    [Test]
    public async Task WillLog_ChecksWhenTheWaitEnds(CancellationToken cancellationToken)
    {
        FakeLogCollector later = new();
        FakeLogger laterLogger = new(later);
        WriteItemFailed(laterLogger, "A-1");
        var laterClock = new ManualTimeProvider();
        var laterContext = new AssertionContext<FakeLogCollector>(later, new StringBuilder("Assert.That(later)"));
        var passing = CatchAsync(async () => await new WillLogAssertion(laterContext, TimeSpan.FromSeconds(5), laterClock, cancellationToken)
            .Matching(ItemFailed).WithProperty("env", "test"));
        await laterClock.WaitForTimerAsync(cancellationToken);
        WriteItemFailed(laterLogger, "A-2", ("env", "test"));
        await Assert.That(await passing).IsNull();

        FakeLogCollector held = OneItemFailed();
        var clock = new ManualTimeProvider();
        var context = new AssertionContext<FakeLogCollector>(held, new StringBuilder("Assert.That(held)"));
        var timedOut = CatchAsync(async () => await new WillLogAssertion(context, TimeSpan.FromSeconds(5), clock, cancellationToken)
            .Matching(ItemFailed).WithProperty("Typo", "A-1"));
        await clock.WaitForTimerAsync(cancellationToken);
        clock.Advance(TimeSpan.FromSeconds(5));
        var timedOutMessage = (await timedOut)!.Message;
        await Assert.That(timedOutMessage).Contains("the wait timed out after 00:00:05: " + TypoOnItemFailed, StringComparison.Ordinal);

        // A check that accepts a missing value matches the first record, and the key check decides there.
        var nullClock = new ManualTimeProvider();
        var nullContext = new AssertionContext<FakeLogCollector>(OneItemFailed(), new StringBuilder("Assert.That(held)"));
        var acceptsMissing = await CatchAsync(async () => await new WillLogAssertion(nullContext, TimeSpan.FromSeconds(5), nullClock, cancellationToken)
            .Matching(ItemFailed).WithProperty("Typo", (string?)null));
        await Assert.That(acceptsMissing!.Message).Contains(TypoOnItemFailed, StringComparison.Ordinal);

        // Cleared after a match: the record without the key that follows does not decide; the next match passes.
        FakeLogCollector reset = new();
        FakeLogger resetLogger = new(reset);
        WriteItemFailed(resetLogger, "A-1", ("env", "test"));
        var cleared = 0;
        var waitsOn = CatchAsync(async () => await Assert.That(reset).WillLog(TimeSpan.FromSeconds(20), cancellationToken)
            .Matching(ItemFailed).WithProperty("env", "test")
            .Where(record =>
            {
                if (Interlocked.Exchange(ref cleared, 1) is 0)
                {
                    reset.Clear();
                    WriteItemFailed(resetLogger, "A-0");
                }

                return true;
            }));
        await Task.Yield();
        WriteItemFailed(resetLogger, "A-2", ("env", "test"));
        await Assert.That(await waitsOn).IsNull();
        await Assert.That(cleared).IsEqualTo(1);

        FakeLogCollector empty = new();
        using (var stop = CancellationTokenSource.CreateLinkedTokenSource(cancellationToken))
        {
            var canceled = CatchAsync(async () => await Assert.That(empty)
                .WillLog(TimeSpan.FromMinutes(5), stop.Token).Matching(ItemFailed).WithProperty("Typo", "A-1"));
            await stop.CancelAsync();
            await Assert.That((await canceled)!.Message).Contains("the wait was canceled with 0 record(s) matched", StringComparison.Ordinal);
        }
    }

    /// <summary>Each sequence step, and each sub-step of an any-order group, is checked against the records of its own
    /// definitions.</summary>
    [Test]
    public async Task HasLoggedSequence_ChecksEachStep(CancellationToken cancellationToken)
    {
        cancellationToken.ThrowIfCancellationRequested();
        FakeLogCollector collector = new();
        FakeLogger logger = new(collector);
        TestLogMessages.ItemFailed(logger, "A-1");
        TestLogMessages.CycleStarted(logger, 3);

        await Assert.That(collector).HasLoggedSequence()
            .Matching(ItemFailed).WithProperty("ItemId", "A-1")
            .Then().Matching(CycleStarted).WithProperty("CycleNumber", "3");

        var simple = await CatchAsync(async () => await Assert.That(collector).HasLoggedSequence()
            .Matching(ItemFailed)
            .Then().Matching(CycleStarted).WithProperty("ItemId", "A-1"));
        var anyOrder = await CatchAsync(async () => await Assert.That(collector).HasLoggedSequence()
            .ThenAnyOrder(
                static step => step.Matching(CycleStarted),
                static step => step.Matching(ItemFailed).WithProperty("Typo", "A-1")));

        await Assert.That(simple!.Message).Contains(
            "WithProperty key \"ItemId\" is carried by none of the 1 record(s) of the matched definition CycleStarted#50 \"Cycle {CycleNumber} started\" (their keys: CycleNumber)",
            StringComparison.Ordinal);
        await Assert.That(anyOrder!.Message).Contains(TypoOnItemFailed, StringComparison.Ordinal);
    }

    /// <summary>MatchingAny is checked only when no listed definition's records carry the key; the failure lists each
    /// definition with its records and keys, or that it has none.</summary>
    [Test]
    public async Task MatchingAny_ListsEachDefinition(CancellationToken cancellationToken)
    {
        cancellationToken.ThrowIfCancellationRequested();
        FakeLogCollector collector = new();
        FakeLogger logger = new(collector);
        TestLogMessages.ItemFailed(logger, "A-1");
        TestLogMessages.CycleStarted(logger, 3);
        TestLogMessages.StartedProcessing(logger);

        await Assert.That(collector).HasLogged().MatchingAny(ItemFailed, CycleStarted).WithProperty("ItemId", "A-1").Once();
        var exception = await CatchAsync(async () => await Assert.That(collector)
            .HasNotLogged().MatchingAny(ItemFailed, CycleStarted, StartedProcessing).WithProperty("Typo", "A-1"));

        await Assert.That(exception!.Message).Contains(
            "WithProperty key \"Typo\" is carried by none of the 3 record(s) of the matched definitions (ItemFailed#9 \"Item {ItemId} failed\": 1 record(s), keys ItemId; "
            + "CycleStarted#50 \"Cycle {CycleNumber} started\": 1 record(s), keys CycleNumber; StartedProcessing#3 \"Started processing\": 1 record(s), keys none)",
            StringComparison.Ordinal);
    }

    /// <summary>A MatchingAny that lists a MatchingCall is checked like one of Matching filters only: the captured call
    /// matches a definition too.</summary>
    [Test]
    public async Task MatchingAny_WithMatchingCall_IsChecked(CancellationToken cancellationToken)
    {
        cancellationToken.ThrowIfCancellationRequested();
        FakeLogCollector collector = new();
        FakeLogger logger = new(collector);
        WriteItemFailed(logger, "A-1");
        TestLogMessages.CycleStarted(logger, 3);
        var itemCall = LogCall.Capture(static log => WriteItemFailed(log, "A-1"));

        await Assert.That(collector).HasLogged()
            .MatchingAny(LogFilter.Matching(CycleStarted), LogFilter.MatchingCall(itemCall)).WithProperty("ItemId", "A-1").Once();
        var exception = await CatchAsync(async () => await Assert.That(collector).HasNotLogged()
            .MatchingAny(LogFilter.Matching(CycleStarted), LogFilter.MatchingCall(itemCall)).WithProperty("Typo", "A-1"));

        await Assert.That(exception!.Message).Contains(
            "WithProperty key \"Typo\" is carried by none of the 2 record(s) of the matched definitions (CycleStarted#50 \"Cycle {CycleNumber} started\": 1 record(s), keys CycleNumber; "
            + "ItemFailed#9 \"Item {ItemId} failed\": 1 record(s), keys ItemId)",
            StringComparison.Ordinal);
    }

    /// <summary>A MatchingAny nested in a MatchingAny, also two levels deep and with a MatchingCall, is checked as the
    /// flat group, each definition instance once (a flat repeat too); a nested
    /// disjunction with a filter that is not a definition leaves the group unchecked, as a flat one does.</summary>
    [Test]
    public async Task MatchingAny_Nested_IsCheckedAsTheFlatGroup(CancellationToken cancellationToken)
    {
        cancellationToken.ThrowIfCancellationRequested();
        FakeLogCollector collector = new();
        FakeLogger logger = new(collector);
        WriteItemFailed(logger, "A-1");
        TestLogMessages.CycleStarted(logger, 3);
        const string Expected =
            "WithProperty key \"Typo\" is carried by none of the 2 record(s) of the matched definitions (CycleStarted#50 \"Cycle {CycleNumber} started\": 1 record(s), keys CycleNumber; "
            + "ItemFailed#9 \"Item {ItemId} failed\": 1 record(s), keys ItemId)";

        var nested = await CatchAsync(async () => await Assert.That(collector).HasNotLogged()
            .MatchingAny(LogFilter.MatchingAny(CycleStarted, ItemFailed)).WithProperty("Typo", "x"));
        var repeated = await CatchAsync(async () => await Assert.That(collector).HasNotLogged()
            .MatchingAny(LogFilter.Matching(CycleStarted), LogFilter.MatchingAny(CycleStarted, ItemFailed)).WithProperty("Typo", "x"));
        await Assert.That(collector).HasNotLogged()
            .MatchingAny(LogFilter.Any(LogFilter.Matching(CycleStarted), LogFilter.AtLevel(LogLevel.Warning))).WithProperty("Typo", "x");

        var itemCall = LogCall.Capture(static log => WriteItemFailed(log, "A-1"));
        var deep = await CatchAsync(async () => await Assert.That(collector).HasNotLogged()
            .MatchingAny(LogFilter.Any(LogFilter.MatchingAny(CycleStarted), LogFilter.MatchingCall(itemCall))).WithProperty("Typo", "x"));
        var flat = await CatchAsync(async () => await Assert.That(collector).HasNotLogged()
            .MatchingAny(CycleStarted, CycleStarted).WithProperty("Typo", "x"));

        await Assert.That(nested!.Message).Contains(Expected, StringComparison.Ordinal);
        await Assert.That(repeated!.Message).Contains(Expected, StringComparison.Ordinal);
        await Assert.That(deep!.Message).Contains(Expected, StringComparison.Ordinal);
        await Assert.That(flat!.Message).Contains(
            "WithProperty key \"Typo\" is carried by none of the 1 record(s) of the matched definition CycleStarted#50 \"Cycle {CycleNumber} started\" (their keys: CycleNumber)",
            StringComparison.Ordinal);
    }

    /// <summary>A definition of a MatchingAny group without records says nothing about the keys its records would carry:
    /// with only the verbose form logged, a key of the terse form is legitimate, so the group is not checked.</summary>
    [Test]
    public async Task MatchingAny_DefinitionWithoutRecords_NoCheck(CancellationToken cancellationToken)
    {
        cancellationToken.ThrowIfCancellationRequested();
        FakeLogCollector collector = new();
        TestLogMessages.ItemFailed(new FakeLogger(collector), "A-1");

        await Assert.That(collector).HasNotLogged().MatchingAny(ItemFailed, CycleStarted).WithProperty("CycleNumber", "3");
        await Assert.That(collector).HasLogged().MatchingAny(ItemFailed, CycleStarted).WithProperty("CycleNumber", "3").Never();
    }

    /// <summary>MatchingCall is checked like Matching; a conjunction composed with MatchingAll or LogFilter.All counts as
    /// part of the chain; a disjunction of other filters, an empty MatchingAny, and a negation rule out nothing.</summary>
    [Test]
    public async Task MatchingCallAndComposedFilters_FollowTheConjunction(CancellationToken cancellationToken)
    {
        cancellationToken.ThrowIfCancellationRequested();
        FakeLogCollector collector = new();
        WriteItemFailed(new FakeLogger(collector), "A-1");

        var call = await CatchAsync(async () => await Assert.That(collector).HasNotLogged()
            .MatchingCall(static log => WriteItemFailed(log, "A-1")).WithProperty("Typo", "A-1"));
        await Assert.That(call!.Message).Contains("is carried by none of the 1 record(s) of the matched definition ItemFailed#9", StringComparison.Ordinal);

        var nested = await CatchAsync(async () => await Assert.That(collector).HasLogged()
            .MatchingAll(LogFilter.Matching(ItemFailed), LogFilter.All(LogFilter.WithProperty("Typo", "A-1"))));
        await Assert.That(nested!.Message).Contains("is carried by none of the 1 record(s)", StringComparison.Ordinal);

        await Assert.That(collector).HasLogged()
            .MatchingAny(LogFilter.Matching(CycleStarted), LogFilter.Containing("Item", StringComparison.Ordinal))
            .WithProperty("ItemId", "A-1");
        await Assert.That(collector).HasNotLogged().MatchingAny().WithProperty("Typo", "A-1");
        await Assert.That(collector).HasLogged().Not(LogFilter.Matching(CycleStarted)).WithProperty("ItemId", "A-1");
        await Assert.That(collector).HasLogged().Matching(ItemFailed).Not(LogFilter.WithProperty("Typo", "A-1"));
    }

    /// <summary>A definition whose records can carry different keys is never checked: created with
    /// <c>recordsShareKeys: false</c> (the documented opt-out), captured from a method that Microsoft.Extensions.Telemetry's
    /// logging generator compiled (this project's own <c>[LoggerMessage]</c> methods), or, the case it guards, captured with
    /// a null <c>[LogProperties]</c> argument whose properties later records carry.</summary>
    [Test]
    public async Task DefinitionsWithVaryingKeys_AreNotChecked(CancellationToken cancellationToken)
    {
        cancellationToken.ThrowIfCancellationRequested();
        var collector = OneItemFailed();
        var optOut = LogDefinition.Create(ItemFailed.Id, ItemFailed.Level, ItemFailed.Template, ItemFailed.PlaceholderNames, recordsShareKeys: false);
        var telemetryCapture = LogDefinition.Capture(static log => TestLogMessages.ItemFailed(log, "x"));
        var plainCapture = LogDefinition.Capture(static log => WriteItemFailed(log, "x"));

        await Assert.That(collector).HasNotLogged().Matching(optOut).WithProperty("Typo", "A-1");
        await Assert.That(collector).HasNotLogged().Matching(telemetryCapture).WithProperty("Typo", "A-1");
        await Assert.That(await CatchAsync(async () => await Assert.That(collector).HasNotLogged().Matching(plainCapture).WithProperty("Typo", "A-1")))
            .IsNotNull();

        FakeLogCollector orders = new();
        FakeLogger ordersLogger = new(orders);
        PlacedOrder bobs = new() { Id = 7, Customer = "bob" };
        KeyCheckLogMessages.Placed(ordersLogger, bobs);
        var placed = LogDefinition.Capture(static log => KeyCheckLogMessages.Placed(log, PlacedOrder.WithoutCustomer));

        await Assert.That(placed.PlaceholderNames).DoesNotContain("order.Customer");
        await Assert.That(orders).HasLogged().Matching(placed).WithProperty("order.Customer", "bob").Once();
    }

    /// <summary>Inside <c>Assert.Multiple()</c> the key failure is recorded, and <c>GetMatch()</c> names it.</summary>
    [Test]
    public async Task AssertMultiple_GetMatchNamesTheKeyFailure(CancellationToken cancellationToken)
    {
        cancellationToken.ThrowIfCancellationRequested();
        var collector = OneItemFailed();
        InvalidOperationException? thrown = null;

        var reported = await CatchAsync(async () =>
        {
            using (Assert.Multiple())
            {
                try
                {
                    _ = await Assert.That(collector).HasLogged().Matching(ItemFailed).WithProperty("Typo", "A-1").Once().GetMatch();
                }
                catch (InvalidOperationException exception)
                {
                    thrown = exception;
                }
            }
        });

        await Assert.That(thrown!.Message).Contains(TypoOnItemFailed, StringComparison.Ordinal);
        await Assert.That(reported!.Message).Contains(TypoOnItemFailed, StringComparison.Ordinal);
    }

    /// <summary>Records that carry no key/value state carry no keys: the failure says so.</summary>
    [Test]
    public async Task RecordsWithoutKeys_ListNone(CancellationToken cancellationToken)
    {
        cancellationToken.ThrowIfCancellationRequested();
        FakeLogCollector collector = new();
        new FakeLogger(collector).Log(LogLevel.Information, new EventId(5, "Custom"), CustomState, null, static (_, _) => "custom");
        var custom = LogDefinition.Create(new EventId(5, "Custom"), LogLevel.Information, template: null);

        var exception = await CatchAsync(async () => await Assert.That(collector).HasNotLogged().Matching(custom).WithProperty("Key", "v"));

        await Assert.That(exception!.Message).Contains(
            "WithProperty key \"Key\" is carried by none of the 1 record(s) of the matched definition Custom#5 \"<no template>\" (their keys: none)",
            StringComparison.Ordinal);
    }

    /// <summary>A line break in the key does not split the explanation's line.</summary>
    [Test]
    public async Task KeyWithLineBreak_StaysOnOneLine(CancellationToken cancellationToken)
    {
        cancellationToken.ThrowIfCancellationRequested();
        var collector = OneItemFailed();

        var exception = await CatchAsync(async () => await Assert.That(collector).HasLogged().Matching(ItemFailed).WithProperty("Ty\npo", "A-1"));

        await Assert.That(exception!.Message).Contains("WithProperty key \"Ty po\" is carried by none", StringComparison.Ordinal);
    }

    /// <summary>Writes a record of <see cref="ItemFailed"/> through <see cref="ILogger.Log{TState}"/> directly, with a key
    /// list such as an enricher extends: no logging generator involved.</summary>
    /// <param name="logger">The logger.</param>
    /// <param name="itemId">The item.</param>
    /// <param name="extra">Further keys the record carries.</param>
    private static void WriteItemFailed(ILogger logger, string itemId, params (string Key, string Value)[] extra)
    {
        List<KeyValuePair<string, object?>> state = [new("ItemId", itemId)];
        foreach (var (key, value) in extra)
            state.Add(new(key, value));
        state.Add(new("{OriginalFormat}", "Item {ItemId} failed"));
        logger.Log(LogLevel.Warning, new EventId(9, "ItemFailed"), state, null, (_, _) => "Item " + itemId + " failed");
    }
}
