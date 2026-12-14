using System;
using System.Collections.Generic;
using System.Globalization;
using System.Threading;
using System.Threading.Tasks;
using LogAssertions;
using Microsoft.Extensions.Logging;
using Microsoft.Extensions.Logging.Testing;
using TUnit.Assertions.Exceptions;

namespace LogAssertions.TUnit.Tests;

/// <summary>Pins scope-shape headlines and notes for <c>WithScopeProperty</c> on the fluent chain (v0.19.0).</summary>
[Timeout(10_000)]
internal sealed class ScopePropertyShapeCheckTests
{
    /// <summary>Logs one record inside a <c>Dictionary&lt;string, string&gt;</c> scope.</summary>
    /// <param name="key">The scope key.</param>
    /// <param name="value">The scope value.</param>
    /// <returns>The collector.</returns>
    private static FakeLogCollector ScopedStrings(string key, string value)
    {
        FakeLogCollector collector = new();
        FakeLogger logger = new(collector, "Category");
        using (logger.BeginScope(new Dictionary<string, string>(StringComparer.Ordinal) { [key] = value }))
            logger.Log(LogLevel.Information, new EventId(1), "m", null, static (state, _) => state);
        return collector;
    }

    /// <summary><c>HasLogged().WithScopeProperty</c> fails with a headline instead of a vacuous zero count.</summary>
    [Test]
    public async Task HasLogged_WrongShapeScope_NamesTheUnreadShape(CancellationToken cancellationToken)
    {
        cancellationToken.ThrowIfCancellationRequested();
        var collector = ScopedStrings("Tenant", "acme");

        var failure = await CatchAsync(async () => await Assert.That(collector).HasLogged().WithScopeProperty("Tenant", "acme").Once());

        await Assert.That(failure!.Message).Contains("WithScopeProperty key \"Tenant\"", StringComparison.Ordinal);
        await Assert.That(failure.Message).Contains("Dictionary`2", StringComparison.Ordinal);
        await Assert.That(failure.Message).Contains("OpenTelemetry and the JSON console formatter", StringComparison.Ordinal);
    }

    /// <summary><c>HasNotLogged().WithScopeProperty</c> does not pass when the key is only in an unread shape.</summary>
    [Test]
    public async Task HasNotLogged_WrongShapeScope_Fails(CancellationToken cancellationToken)
    {
        cancellationToken.ThrowIfCancellationRequested();
        var collector = ScopedStrings("Tenant", "acme");

        var failure = await CatchAsync(async () => await Assert.That(collector).HasNotLogged().WithScopeProperty("Tenant"));

        await Assert.That(failure!.Message).Contains("WithScopeProperty key \"Tenant\"", StringComparison.Ordinal);
    }

    /// <summary>The failure snapshot notes the unread shape under the record.</summary>
    [Test]
    public async Task HasLogged_WrongShapeScope_NotesTheRecord(CancellationToken cancellationToken)
    {
        cancellationToken.ThrowIfCancellationRequested();
        var collector = ScopedStrings("Tenant", "acme");

        var failure = await CatchAsync(async () => await Assert.That(collector).HasLogged().WithScopeProperty("Tenant").Once());

        await Assert.That(failure!.Message).Contains("scope key \"Tenant\" is carried only in Dictionary`2", StringComparison.Ordinal);
    }

    /// <summary>Inside <c>Assert.Multiple()</c> the shape failure is recorded and <c>GetMatch()</c> names it.</summary>
    [Test]
    public async Task AssertMultiple_GetMatchNamesTheShapeFailure(CancellationToken cancellationToken)
    {
        cancellationToken.ThrowIfCancellationRequested();
        var collector = ScopedStrings("Tenant", "acme");
        InvalidOperationException? thrown = null;

        AssertionException? reported = await CatchAsync(async () =>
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

        await Assert.That(thrown!.Message).Contains("WithScopeProperty key \"Tenant\"", StringComparison.Ordinal);
        await Assert.That(reported).IsNotNull();
        await Assert.That(reported!.Message).Contains("WithScopeProperty key \"Tenant\"", StringComparison.Ordinal);
    }

    /// <summary>A conjunction passed to <c>WithFilter</c> is searched for its scope-property check as well.</summary>
    [Test]
    public async Task HasLogged_WrongShapeScopeInsideConjunction_NamesTheUnreadShape(CancellationToken cancellationToken)
    {
        cancellationToken.ThrowIfCancellationRequested();
        var collector = ScopedStrings("Tenant", "acme");

        var failure = await CatchAsync(async () => await Assert.That(collector).HasLogged()
            .WithFilter(LogFilter.All(LogFilter.All(LogFilter.WithScopeProperty("Tenant", "acme")), LogFilter.Containing("m", StringComparison.Ordinal)))
            .Once());

        await Assert.That(failure!.Message).Contains("WithScopeProperty key \"Tenant\"", StringComparison.Ordinal);
        await Assert.That(failure.Message).Contains("Dictionary`2", StringComparison.Ordinal);
    }

    /// <summary>A sequence step with <c>WithScopeProperty</c> on a key only in an unread shape fails with the shape headline.</summary>
    [Test]
    public async Task HasLoggedSequence_WrongShapeScope_NamesTheUnreadShape(CancellationToken cancellationToken)
    {
        cancellationToken.ThrowIfCancellationRequested();
        var collector = ScopedStrings("Tenant", "acme");

        var failure = await CatchAsync(async () => await Assert.That(collector).HasLoggedSequence()
            .WithScopeProperty("Tenant", "acme"));

        await Assert.That(failure!.Message).Contains("WithScopeProperty key \"Tenant\"", StringComparison.Ordinal);
        await Assert.That(failure.Message).Contains("Dictionary`2", StringComparison.Ordinal);
    }

    /// <summary>A <c>WillLog</c> wait that is canceled names the unread shape after the headline.</summary>
    [Test]
    public async Task WillLog_CanceledWithWrongShapeScope_NamesTheUnreadShape(CancellationToken cancellationToken)
    {
        cancellationToken.ThrowIfCancellationRequested();
        var collector = ScopedStrings("Tenant", "acme");
        using CancellationTokenSource canceled = new();
        await canceled.CancelAsync();

        var failure = await CatchAsync(async () => await Assert.That(collector).WillLog(TimeSpan.FromSeconds(30), canceled.Token)
            .WithScopeProperty("Tenant", "acme").Once());

        await Assert.That(failure!.Message).Contains("the wait was canceled: WithScopeProperty key \"Tenant\"", StringComparison.Ordinal);
        await Assert.That(failure.Message).Contains("Dictionary`2", StringComparison.Ordinal);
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
}
