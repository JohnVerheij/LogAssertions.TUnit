using System;
using System.Collections.Generic;
using System.Linq;
using System.Threading;
using System.Threading.Tasks;
using LogAssertions;
using Microsoft.Extensions.Logging;
using Microsoft.Extensions.Logging.Testing;

namespace LogAssertions.Tests;

/// <summary>
/// Tests for the event-driven waits (<see cref="FakeLogCollectorWaitExtensions"/>) and for
/// <see cref="LogCollectorBuilder.CreateDiscarding"/>. No test waits on the real clock: background work runs after a
/// <see cref="Task.Yield"/>, and a wait reacts to the record whether it arrives before, during, or after the call.
/// </summary>
[Category("Smoke")]
[Timeout(10_000)]
internal sealed class FakeLogCollectorWaitTests
{
    private static readonly ILogRecordFilter Ready = LogFilter.Containing("ready", StringComparison.Ordinal);

    // --- WaitForLogAsync ---

    /// <summary>A record logged before the wait counts: the wait returns at once with it.</summary>
    [Test]
    public async Task WaitForLogAsync_RecordAlreadyLogged_ReturnsAtOnce(CancellationToken cancellationToken)
    {
        var collector = new FakeLogCollector();
        var logger = new FakeLogger(collector, "Test");
        Write(logger, "service ready");

        var record = await collector.WaitForLogAsync(Ready, cancellationToken);

        await Assert.That(record.Message).IsEqualTo("service ready");
    }

    /// <summary>A record logged after the wait started completes it, and earlier non-matching records do not.</summary>
    [Test]
    public async Task WaitForLogAsync_RecordLoggedLater_CompletesOnArrival(CancellationToken cancellationToken)
    {
        var collector = new FakeLogCollector();
        var logger = new FakeLogger(collector, "Test");
        Write(logger, "starting");

        var wait = StartWait(collector, Ready, cancellationToken);
        await Assert.That(wait.IsCompleted).IsFalse();

        Write(logger, "service ready");
        var record = await wait;

        await Assert.That(record.Message).IsEqualTo("service ready");
    }

    /// <summary>A record logged on another thread while the wait runs is seen.</summary>
    [Test]
    public async Task WaitForLogAsync_RecordLoggedOnAnotherThread_IsSeen(CancellationToken cancellationToken)
    {
        var collector = new FakeLogCollector();
        var logger = new FakeLogger(collector, "Worker");

        _ = Task.Run(
            async () =>
            {
                await Task.Yield();
                Write(logger, "tick");
                Write(logger, "worker ready", LogLevel.Warning);
            },
            cancellationToken);

        var record = await collector.WaitForLogAsync(
            LogFilter.All(LogFilter.AtLevel(LogLevel.Warning), Ready),
            cancellationToken);

        await Assert.That(record.Category).IsEqualTo("Worker");
    }

    /// <summary>The predicate overload matches like a filter.</summary>
    [Test]
    public async Task WaitForLogAsync_Predicate_ReturnsTheFirstMatch(CancellationToken cancellationToken)
    {
        var collector = new FakeLogCollector();
        var logger = new FakeLogger(collector, "Test");
        Write(logger, "a", LogLevel.Information);
        Write(logger, "b", LogLevel.Error);
        Write(logger, "c", LogLevel.Error);

        var record = await collector.WaitForLogAsync(static r => r.Level == LogLevel.Error, cancellationToken);

        await Assert.That(record.Message).IsEqualTo("b");
    }

    /// <summary>A record logged after <see cref="FakeLogCollector.Clear"/> during a wait is still seen.</summary>
    [Test]
    public async Task WaitForLogAsync_ClearDuringTheWait_LaterRecordIsSeen(CancellationToken cancellationToken)
    {
        var collector = new FakeLogCollector();
        var logger = new FakeLogger(collector, "Test");
        Write(logger, "one");
        Write(logger, "two");

        var wait = StartWait(collector, Ready, cancellationToken);
        collector.Clear();
        Write(logger, "ready after clear");

        await Assert.That((await wait).Message).IsEqualTo("ready after clear");
    }

    /// <summary>Several waits on one collector run independently.</summary>
    [Test]
    public async Task WaitForLogAsync_ConcurrentWaits_EachCompletes(CancellationToken cancellationToken)
    {
        var collector = new FakeLogCollector();
        var logger = new FakeLogger(collector, "Test");

        var first = StartWait(collector, LogFilter.Containing("first", StringComparison.Ordinal), cancellationToken);
        var second = StartWait(collector, LogFilter.Containing("second", StringComparison.Ordinal), cancellationToken);
        Write(logger, "second");
        Write(logger, "first");

        await Assert.That((await first).Message).IsEqualTo("first");
        await Assert.That((await second).Message).IsEqualTo("second");
    }

    /// <summary>Canceling the wait throws <see cref="OperationCanceledException"/> naming the filter and counts. The
    /// filter cancels while it evaluates the first record, so the wait has seen exactly one record, whatever the
    /// scheduling.</summary>
    [Test]
    public async Task WaitForLogAsync_Canceled_ThrowsWithDiagnostics(CancellationToken cancellationToken)
    {
        var collector = new FakeLogCollector();
        var logger = new FakeLogger(collector, "Test");
        Write(logger, "starting");
        using var cts = CancellationTokenSource.CreateLinkedTokenSource(cancellationToken);

        var exception = await Assert.That(async () => await collector.WaitForLogAsync(new CancelingFilter(cts), cts.Token))
            .Throws<OperationCanceledException>();

        await Assert.That(exception!.Message).Contains("Waiting for 1 log record(s) where cancels on the first record");
        await Assert.That(exception.Message).Contains("0 matched among the 1 record(s) collected");
        await Assert.That(exception.CancellationToken).IsEqualTo(cts.Token);
    }

    /// <summary>A canceled wait from another thread also throws, whatever it had read.</summary>
    [Test]
    public async Task WaitForLogAsync_CanceledFromAnotherThread_Throws(CancellationToken cancellationToken)
    {
        var collector = new FakeLogCollector();
        using var cts = CancellationTokenSource.CreateLinkedTokenSource(cancellationToken);

        _ = Task.Run(
            async () =>
            {
                await Task.Yield();
                await cts.CancelAsync();
            },
            cancellationToken);

        await Assert.That(async () => await collector.WaitForLogAsync(Ready, cts.Token))
            .Throws<OperationCanceledException>();
    }

    /// <summary>A canceled token throws before anything is read.</summary>
    [Test]
    public async Task WaitForLogAsync_PreCanceledToken_Throws(CancellationToken cancellationToken)
    {
        cancellationToken.ThrowIfCancellationRequested();
        var collector = new FakeLogCollector();
        using var cts = new CancellationTokenSource();
        await cts.CancelAsync();

        await Assert.That(async () => await collector.WaitForLogAsync(Ready, cts.Token))
            .Throws<OperationCanceledException>();
    }

    /// <summary>Records already collected count, also when the token is already canceled: the collector holds the
    /// matching record, so the wait returns it instead of throwing.</summary>
    [Test]
    public async Task WaitForLogAsync_PreCanceledToken_RecordAlreadyCollected_ReturnsIt(CancellationToken cancellationToken)
    {
        cancellationToken.ThrowIfCancellationRequested();
        var collector = new FakeLogCollector();
        Write(new FakeLogger(collector, "Test"), "service ready");
        using var cts = new CancellationTokenSource();
        await cts.CancelAsync();

        var record = await collector.WaitForLogAsync(Ready, cts.Token);

        await Assert.That(record.Message).IsEqualTo("service ready");
    }

    /// <summary>A record that arrives and a cancellation right after it: the wait returns the record either way. When
    /// the stream reads the record before the cancellation, the stream returns it; when the cancellation comes first,
    /// the stream throws before it reads the records it holds, and the wait returns the record from the collector.
    /// Timing decides which path runs; the pre-canceled tests above pin the second one deterministically.</summary>
    [Test]
    public async Task WaitForLogAsync_CanceledRightAfterTheRecordArrived_ReturnsIt(CancellationToken cancellationToken)
    {
        var collector = new FakeLogCollector();
        var logger = new FakeLogger(collector, "Test");
        using var cts = CancellationTokenSource.CreateLinkedTokenSource(cancellationToken);
        var wait = StartWait(collector, Ready, cts.Token);
        await Assert.That(wait.IsCompleted).IsFalse();

        Write(logger, "service ready");
        await cts.CancelAsync();

        await Assert.That((await wait).Message).IsEqualTo("service ready");
    }

    /// <summary>A canceled wait counts what the collector holds: the message names the records collected and the
    /// matching ones among them, also when the wait was canceled before it read any.</summary>
    [Test]
    public async Task WaitForLogsAsync_PreCanceledToken_NotEnoughCollected_NamesWhatTheCollectorHolds(CancellationToken cancellationToken)
    {
        cancellationToken.ThrowIfCancellationRequested();
        var collector = new FakeLogCollector();
        var logger = new FakeLogger(collector, "Test");
        Write(logger, "ready 1");
        Write(logger, "noise");
        using var cts = new CancellationTokenSource();
        await cts.CancelAsync();

        var exception = await Assert.That(async () => await collector.WaitForLogsAsync(Ready, 2, cts.Token))
            .Throws<OperationCanceledException>();

        await Assert.That(exception!.Message).IsEqualTo(Lines(
            "Waiting for 2 log record(s) where Message contains \"ready\" (Ordinal): 1 matched among the 2 record(s) collected before the wait was canceled.",
            "",
            "Captured records (2 total):",
            "  [info] Test: ready 1",
            "  [info] Test: noise"));
        await Assert.That(exception.CancellationToken).IsEqualTo(cts.Token);
    }

    /// <summary>A caller that writes its own failure (WillLog) gets the first line only: no listing is built.</summary>
    [Test]
    public async Task WaitForMatchesAsync_WithoutListing_KeepsTheFirstLine(CancellationToken cancellationToken)
    {
        cancellationToken.ThrowIfCancellationRequested();
        var collector = new FakeLogCollector();
        Write(new FakeLogger(collector, "Test"), "noise");
        using var cts = new CancellationTokenSource();
        await cts.CancelAsync();

        var exception = await Assert.That(async () => await FakeLogCollectorWaitExtensions.WaitForMatchesAsync(
                collector, Ready, 1, listRecordsOnCancellation: false, cts.Token))
            .Throws<OperationCanceledException>();

        await Assert.That(exception!.Message).IsEqualTo(
            "Waiting for 1 log record(s) where Message contains \"ready\" (Ordinal): 0 matched among the 1 record(s) collected before the wait was canceled.");
    }

    /// <summary>A canceled wait lists the last 50 records the collector holds, after a line that counts the earlier
    /// ones, as an assertion failure does.</summary>
    [Test]
    public async Task WaitForLogsAsync_Canceled_ListsTheLast50Records(CancellationToken cancellationToken)
    {
        cancellationToken.ThrowIfCancellationRequested();
        var collector = new FakeLogCollector();
        var logger = new FakeLogger(collector, "Test");
        for (var i = 1; i <= 52; i++)
            Write(logger, "noise " + i.ToString(System.Globalization.CultureInfo.InvariantCulture));
        using var cts = new CancellationTokenSource();
        await cts.CancelAsync();

        var exception = await Assert.That(async () => await collector.WaitForLogAsync(Ready, cts.Token))
            .Throws<OperationCanceledException>();

        await Assert.That(exception!.Message).Contains(Lines(
            "Captured records (52 total):",
            "  (2 earlier record(s) not shown)",
            "  [info] Test: noise 3"), StringComparison.Ordinal);
        await Assert.That(exception.Message).EndsWith(Lines("  [info] Test: noise 52"), StringComparison.Ordinal);
        await Assert.That(exception.Message).DoesNotContain("noise 2" + Environment.NewLine, StringComparison.Ordinal);
    }

    /// <summary>A canceled wait names its filter on one line, also when a substring of the filter holds a line break.</summary>
    [Test]
    public async Task WaitForLogsAsync_CanceledWithLineBreakInFilter_NamesTheFilterOnOneLine(CancellationToken cancellationToken)
    {
        cancellationToken.ThrowIfCancellationRequested();
        var collector = new FakeLogCollector();
        using var cts = new CancellationTokenSource();
        await cts.CancelAsync();

        var exception = await Assert.That(async () => await collector.WaitForLogsAsync(
                LogFilter.Containing("ready\r\nnow", StringComparison.Ordinal), 1, cts.Token))
            .Throws<OperationCanceledException>();

        await Assert.That(exception!.Message).IsEqualTo(Lines(
            "Waiting for 1 log record(s) where Message contains \"ready now\" (Ordinal): 0 matched among the 0 record(s) collected before the wait was canceled.",
            "",
            "Captured records (0 total):",
            "  (no records)"));
    }

    /// <summary>A count far beyond any real test allocates nothing up front: the wait starts and ends on its
    /// token.</summary>
    [Test]
    public async Task WaitForLogsAsync_HugeCount_EndsOnTheToken(CancellationToken cancellationToken)
    {
        cancellationToken.ThrowIfCancellationRequested();
        var collector = new FakeLogCollector();
        using var cts = new CancellationTokenSource();
        await cts.CancelAsync();

        var exception = await Assert.That(async () => await collector.WaitForLogsAsync(Ready, int.MaxValue, cts.Token))
            .Throws<OperationCanceledException>();
        await Assert.That(exception!.Message).Contains("Waiting for 2147483647 log record(s)");
    }

    /// <summary>Null arguments and a non-positive count are rejected.</summary>
    [Test]
    public async Task Waits_InvalidArguments_Throw(CancellationToken cancellationToken)
    {
        var collector = new FakeLogCollector();

        await Assert.That(async () => await ((FakeLogCollector)null!).WaitForLogAsync(Ready, cancellationToken)).Throws<ArgumentNullException>();
        await Assert.That(async () => await collector.WaitForLogAsync((ILogRecordFilter)null!, cancellationToken)).Throws<ArgumentNullException>();
        await Assert.That(async () => await collector.WaitForLogAsync((Func<FakeLogRecord, bool>)null!, cancellationToken)).Throws<ArgumentNullException>();
        await Assert.That(async () => await collector.WaitForLogsAsync(Ready, 0, cancellationToken)).Throws<ArgumentOutOfRangeException>();
    }

    // --- WaitForLogsAsync ---

    /// <summary>The count form returns the first <c>count</c> matching records in the order they were logged.</summary>
    [Test]
    public async Task WaitForLogsAsync_ReturnsTheFirstCountMatches(CancellationToken cancellationToken)
    {
        var collector = new FakeLogCollector();
        var logger = new FakeLogger(collector, "Test");
        Write(logger, "ready 1");

        _ = Task.Run(
            async () =>
            {
                await Task.Yield();
                Write(logger, "noise");
                Write(logger, "ready 2");
                Write(logger, "ready 3");
                Write(logger, "ready 4");
            },
            cancellationToken);

        var records = await collector.WaitForLogsAsync(Ready, 3, cancellationToken);

        await Assert.That(records.Count).IsEqualTo(3);
        await Assert.That(records[0].Message).IsEqualTo("ready 1");
        await Assert.That(records[2].Message).IsEqualTo("ready 3");
    }

    /// <summary>Should the record stream end before enough records matched (the collector's never ends today), the
    /// wait fails and says what it saw, instead of returning fewer records than asked for.</summary>
    [Test]
    public async Task WaitForLogsAsync_StreamEndsBeforeEnoughMatched_Fails(CancellationToken cancellationToken)
    {
        var collector = new FakeLogCollector();
        var logger = new FakeLogger(collector, "Test");
        Write(logger, "ready 1");
        Write(logger, "noise");

        var exception = await Assert.That(async () =>
                await FakeLogCollectorWaitExtensions.ReadMatchesAsync(EndingStream(collector.GetSnapshot()), Ready, 2, cancellationToken))
            .Throws<InvalidOperationException>();

        await Assert.That(exception!.Message).IsEqualTo("The collector's record stream ended after 2 record(s), 1 of 2 matching.");
    }

    // --- CreateDiscarding ---

    /// <summary>The discarding factory's loggers are enabled at and above the minimum level, and logging through them
    /// (with a scope) keeps nothing and does not throw.</summary>
    [Test]
    public async Task CreateDiscarding_EnabledAtAndAboveTheMinimum(CancellationToken cancellationToken)
    {
        cancellationToken.ThrowIfCancellationRequested();
        using var factory = LogCollectorBuilder.CreateDiscarding(LogLevel.Information);
        var logger = factory.CreateLogger("Test");

        await Assert.That(logger.IsEnabled(LogLevel.Debug)).IsFalse();
        await Assert.That(logger.IsEnabled(LogLevel.Information)).IsTrue();
        await Assert.That(logger.IsEnabled(LogLevel.Critical)).IsTrue();
        await Assert.That(logger.IsEnabled(LogLevel.None)).IsFalse();

        using (logger.BeginScope("scope"))
        {
            Write(logger, "discarded", LogLevel.Error);
        }
    }

    /// <summary>By default every level is enabled.</summary>
    [Test]
    public async Task CreateDiscarding_DefaultEnablesTrace(CancellationToken cancellationToken)
    {
        cancellationToken.ThrowIfCancellationRequested();
        using var factory = LogCollectorBuilder.CreateDiscarding();

        await Assert.That(factory.CreateLogger("Test").IsEnabled(LogLevel.Trace)).IsTrue();
    }

    /// <summary>A scope is the same non-null instance for every state, as with <c>NullLogger</c>, so code that
    /// requires a scope instance runs; disposing it, also twice, does nothing.</summary>
    [Test]
    public async Task CreateDiscarding_BeginScopeReturnsASharedScope(CancellationToken cancellationToken)
    {
        cancellationToken.ThrowIfCancellationRequested();
        using var factory = LogCollectorBuilder.CreateDiscarding();
        var logger = factory.CreateLogger<FakeLogCollectorWaitTests>();

        var first = logger.BeginScope("first");
        var second = logger.BeginScope(new Dictionary<string, object>(StringComparer.Ordinal) { ["key"] = 1 });

        await Assert.That(first).IsNotNull();
        await Assert.That(second).IsSameReferenceAs(first);
        first!.Dispose();
        first.Dispose();
        Write(logger, "after the scope", LogLevel.Information);
    }

    /// <summary>A filter that cancels the wait while it evaluates a record, and matches nothing.</summary>
    private sealed class CancelingFilter(CancellationTokenSource source) : ILogRecordFilter
    {
        /// <inheritdoc/>
        public string Description => "cancels on the first record";

        /// <inheritdoc/>
        public bool Matches(FakeLogRecord record)
        {
            source.Cancel();
            return false;
        }
    }

    /// <summary>Yields <paramref name="records"/>, each after a yield of the thread, and then ends.</summary>
    /// <param name="records">The records to yield.</param>
    /// <returns>A record stream that ends.</returns>
    private static async IAsyncEnumerable<FakeLogRecord> EndingStream(IEnumerable<FakeLogRecord> records)
    {
        foreach (var record in records)
        {
            await Task.Yield();
            yield return record;
        }
    }

    /// <summary>Starts a wait as a task the test can inspect before awaiting it.</summary>
    private static Task<FakeLogRecord> StartWait(FakeLogCollector collector, ILogRecordFilter filter, CancellationToken cancellationToken)
        => collector.WaitForLogAsync(filter, cancellationToken);

    /// <summary>Joins lines as the rendering writes them: each ended by <see cref="Environment.NewLine"/>.</summary>
    private static string Lines(params string[] lines) => string.Concat(lines.Select(static line => line + Environment.NewLine));

    /// <summary>Writes one record through <see cref="ILogger.Log{TState}"/> directly.</summary>
    private static void Write(ILogger logger, string message, LogLevel level = LogLevel.Information)
        => logger.Log(level, new EventId(1), message, exception: null, static (state, _) => state);
}
