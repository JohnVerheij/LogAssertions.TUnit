using System;
using System.Collections.Generic;
using System.Collections.ObjectModel;
using System.Text;
using System.Threading;
using System.Threading.Tasks;
using Microsoft.Extensions.Logging.Testing;
using TUnit.Assertions.Core;
using TUnit.Assertions.Exceptions;
using TUnit.Core;

namespace LogAssertions.TUnit.Tests;

/// <summary>
/// The value-returning terminators inside <c>Assert.Multiple()</c>. TUnit records a failed assertion there instead of
/// throwing it, so <c>GetMatch()</c> and <c>GetMatches()</c> have no match to return: they throw
/// <see cref="InvalidOperationException"/> naming the failure instead of returning a made-up value, and the scope still
/// reports the original failure when it ends.
/// </summary>
[Category("Smoke")]
[Timeout(15_000)]
internal sealed class AssertMultipleTerminatorTests
{
    private static readonly TimeSpan Bound = TimeSpan.FromSeconds(5);

    /// <summary>A failed <c>HasLogged()</c> (no match) or <c>WillLog()</c> (more matches than <c>Once()</c> allows) inside
    /// the scope: the terminator throws, naming the failure; caught or not, the scope reports the original failure.</summary>
    [Test]
    [Arguments("HasLogged().GetMatch()")]
    [Arguments("HasLogged().GetMatches()")]
    [Arguments("WillLog().GetMatch()")]
    [Arguments("WillLog().GetMatches()")]
    public async Task FailedAssertion_TerminatorThrows_AndTheScopeReportsTheFailure(string terminator, CancellationToken cancellationToken)
    {
        var collector = new FakeLogCollector();
        var logger = new FakeLogger(collector, "Multiple");
        DirectLog.Write(logger, "ready 1");
        DirectLog.Write(logger, "ready 2");
        Func<Task> run = terminator switch
        {
            "HasLogged().GetMatch()" => async () => _ = await Assert.That(collector).HasLogged().Containing("absent", StringComparison.Ordinal).Once().GetMatch(),
            "HasLogged().GetMatches()" => async () => _ = await Assert.That(collector).HasLogged().Containing("absent", StringComparison.Ordinal).GetMatches(),
            "WillLog().GetMatch()" => async () => _ = await Assert.That(collector).WillLog(Bound, cancellationToken).Containing("ready", StringComparison.Ordinal).Once().GetMatch(),
            _ => async () => _ = await Assert.That(collector).WillLog(Bound, cancellationToken).Containing("ready", StringComparison.Ordinal).Once().GetMatches(),
        };
        var failure = terminator.StartsWith("HasLogged", StringComparison.Ordinal)
            ? "0 record(s) matched"
            : "2 record(s) matched, more than the maximum of 1";

        InvalidOperationException? thrown = null;
        var reported = await CatchAsync<AssertionException>(async () =>
        {
            using (Assert.Multiple())
            {
                try
                {
                    await run();
                }
                catch (InvalidOperationException exception)
                {
                    thrown = exception;
                }
            }
        });
        var uncaught = await CatchAsync<Exception>(async () =>
        {
            using (Assert.Multiple())
            {
                await run();
            }
        });

        await Assert.That(thrown).IsNotNull();
        await Assert.That(thrown!.Message).StartsWith(
            terminator.Split('.')[1] + " has no match to return: the assertion failed inside Assert.Multiple(), which records the failure instead of throwing it. The failure:",
            StringComparison.Ordinal);
        await Assert.That(thrown.Message).Contains("The failure:" + Environment.NewLine + "Expected ", StringComparison.Ordinal);
        await Assert.That(thrown.Message).Contains(failure, StringComparison.Ordinal);
        await Assert.That(reported!.Message).Contains(failure, StringComparison.Ordinal);
        await Assert.That(uncaught).IsTypeOf<AssertionException>();
        await Assert.That(uncaught!.Message).Contains(failure, StringComparison.Ordinal);
    }

    /// <summary>The same assertion instance passes, then fails when it is evaluated again inside the scope (a second
    /// matching record arrived in between): <c>GetMatch()</c> throws instead of returning the match of the first check.
    /// The instance is built directly, because TUnit's analyzer only allows an awaited <c>Assert.That</c>.</summary>
    [Test]
    [Arguments("HasLogged")]
    [Arguments("WillLog")]
    public async Task ReEvaluatedAssertion_FailingTheSecondTime_DoesNotReturnTheOldMatch(string assertion, CancellationToken cancellationToken)
    {
        var collector = new FakeLogCollector();
        var logger = new FakeLogger(collector, "Again");
        DirectLog.Write(logger, "ready 1");
        var context = new AssertionContext<FakeLogCollector>(collector, new StringBuilder("Assert.That(collector)"));
        Func<Task<FakeLogRecord>> getMatch;
        if (assertion is "HasLogged")
            getMatch = new HasLoggedAssertion(context).Containing("ready", StringComparison.Ordinal).Once().GetMatch;
        else
            getMatch = new WillLogAssertion(context, Bound, TimeProvider.System, cancellationToken).Containing("ready", StringComparison.Ordinal).Once().GetMatch;

        var first = await getMatch();
        DirectLog.Write(logger, "ready 2");
        FakeLogRecord? second = null;
        InvalidOperationException? thrown = null;
        var reported = await CatchAsync<AssertionException>(async () =>
        {
            using (Assert.Multiple())
            {
                try
                {
                    second = await getMatch();
                }
                catch (InvalidOperationException exception)
                {
                    thrown = exception;
                }
            }
        });

        await Assert.That(first.Message).IsEqualTo("ready 1");
        await Assert.That(second).IsNull();
        await Assert.That(thrown).IsNotNull();
        await Assert.That(thrown!.Message).Contains("2 record(s) matched", StringComparison.Ordinal);
        await Assert.That(reported!.Message).Contains("2 record(s) matched", StringComparison.Ordinal);
    }

    /// <summary>A passing assertion inside the scope returns its matches as usual.</summary>
    [Test]
    public async Task PassedAssertion_ReturnsTheMatches(CancellationToken cancellationToken)
    {
        var collector = new FakeLogCollector();
        DirectLog.Write(new FakeLogger(collector, "Multiple"), "ready");

        using (Assert.Multiple())
        {
            var match = await Assert.That(collector).HasLogged().Containing("ready", StringComparison.Ordinal).Once().GetMatch();
            var waited = await Assert.That(collector).WillLog(Bound, cancellationToken).Containing("ready", StringComparison.Ordinal).GetMatches();

            await Assert.That(match.Message).IsEqualTo("ready");
            await Assert.That(waited).Count().IsEqualTo(1);
        }
    }

    /// <summary>Pins the README on <c>GetScopeValue</c> inside the scope: the lookup is not an assertion, so a missing
    /// key throws out of the scope at once and the next assertion does not run; when an assertion before it has already
    /// failed, the scope reports that failure in its place.</summary>
    [Test]
    public async Task ScopeValueLookup_MissingKey_LeavesTheScope(CancellationToken cancellationToken)
    {
        cancellationToken.ThrowIfCancellationRequested();
        var record = RecordWithUnreadScope();
        var nextRan = false;

        var thrown = await CatchAsync<Exception>(async () =>
        {
            using (Assert.Multiple())
            {
                await Assert.That(record.GetScopeValue<string>("OrderJson")).IsEqualTo("{}");
                nextRan = true;
                await Assert.That(record.GetScopeValue<int>("OrderId")).IsEqualTo(42);
            }
        });
        var replaced = await CatchAsync<Exception>(async () =>
        {
            using (Assert.Multiple())
            {
                await Assert.That(record.Message).IsEqualTo("other");
                await Assert.That(record.GetScopeValue<string>("OrderJson")).IsEqualTo("{}");
            }
        });

        await Assert.That(thrown).IsTypeOf<KeyNotFoundException>();
        await Assert.That(nextRan).IsFalse();
        await Assert.That(replaced).IsTypeOf<AssertionException>();
        await Assert.That(replaced!.Message).Contains("Expected to be equal to \"other\"", StringComparison.Ordinal);
        await Assert.That(replaced.Message).DoesNotContain("OrderJson", StringComparison.Ordinal);
    }

    /// <summary>Pins the README's lambda form: passed in a lambda, the lookup runs inside the assertion, so TUnit records
    /// its exception as a failure, the next assertion runs, and the scope reports both, each with the lookup's exception
    /// as its inner exception.</summary>
    [Test]
    public async Task ScopeValueLookup_InALambda_IsRecordedAsAFailure(CancellationToken cancellationToken)
    {
        cancellationToken.ThrowIfCancellationRequested();
        var record = RecordWithUnreadScope();
        var nextRan = false;

        var reported = await CatchAsync<AssertionException>(async () =>
        {
            using (Assert.Multiple())
            {
                await Assert.That(() => record.GetScopeValue<string>("OrderJson")).IsEqualTo("{}");
                nextRan = true;
                await Assert.That(() => record.GetScopeValue<int>("OrderId")).IsEqualTo(42);
            }
        });
        var failures = reported!.InnerException is AggregateException aggregate ? aggregate.InnerExceptions : ReadOnlyCollection<Exception>.Empty;

        await Assert.That(nextRan).IsTrue();
        await Assert.That(reported.Message).Contains("but threw KeyNotFoundException", StringComparison.Ordinal);
        await Assert.That(failures.Count).IsEqualTo(2);
        await Assert.That(failures[0].InnerException).IsTypeOf<KeyNotFoundException>();
        await Assert.That(failures[1].InnerException!.Message).Contains("a scope of type Dictionary<string, string> carries it", StringComparison.Ordinal);
    }

    /// <summary>Returns a record logged inside a <c>Dictionary&lt;string, string&gt;</c> scope holding <c>OrderId</c>, a
    /// shape <c>GetScopeValue</c> does not read.</summary>
    /// <returns>The record.</returns>
    private static FakeLogRecord RecordWithUnreadScope()
    {
        var collector = new FakeLogCollector();
        var logger = new FakeLogger(collector, "Multiple");
        using (logger.BeginScope(new Dictionary<string, string>(StringComparer.Ordinal) { ["OrderId"] = "42" }))
            DirectLog.Write(logger, "m");
        return collector.LatestRecord;
    }

    /// <summary>Runs <paramref name="run"/> and returns the <typeparamref name="TException"/> it threw, or
    /// <see langword="null"/>.</summary>
    /// <typeparam name="TException">The exception type to catch.</typeparam>
    /// <param name="run">The code to run.</param>
    /// <returns>The exception, or <see langword="null"/> when none was thrown.</returns>
    private static async Task<TException?> CatchAsync<TException>(Func<Task> run)
        where TException : Exception
    {
        try
        {
            await run();
            return null;
        }
        catch (TException exception)
        {
            return exception;
        }
    }
}
