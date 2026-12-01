using System;
using System.Collections.Generic;
using System.Threading;
using System.Threading.Tasks;
using Microsoft.Extensions.Logging;
using Microsoft.Extensions.Logging.Testing;
using TUnit.Assertions.Exceptions;

namespace LogAssertions.TUnit.Tests;

/// <summary>
/// Pins <c>WithProperty&lt;T&gt;(key, value)</c> on the chain comparing as logged (v0.18.0): a moment with milliseconds
/// matches the record logged in the same second, so an absence check that used to pass now fails, and a mismatch shows the
/// expected value's logged text next to its full value, never two texts that look the same.
/// </summary>
[Category("Smoke")]
[Timeout(10_000)]
internal sealed class LoggedValueChainTests
{
    /// <summary>A moment with milliseconds, as <c>TimeProvider.GetUtcNow()</c> gives one.</summary>
    private static readonly DateTimeOffset CanceledAt = new(2026, 11, 30, 14, 5, 6, 123, TimeSpan.Zero);

    /// <summary>A collector with one record whose <c>CanceledAt</c> property is <see cref="CanceledAt"/>.</summary>
    /// <returns>The collector.</returns>
    private static FakeLogCollector OneCancellation()
    {
        FakeLogCollector collector = new();
        List<KeyValuePair<string, object?>> state = [new("CanceledAt", CanceledAt)];
        new FakeLogger(collector, "Orders").Log(LogLevel.Information, default, state, null, static (_, _) => "order canceled");
        return collector;
    }

    /// <summary>The value the code logged matches its record, so the absence check fails where it used to pass.</summary>
    [Test]
    public async Task SameMoment_MatchesItsRecord(CancellationToken cancellationToken)
    {
        cancellationToken.ThrowIfCancellationRequested();
        var collector = OneCancellation();

        await Assert.That(collector).HasLogged().WithProperty("CanceledAt", CanceledAt).Once();
        await Assert.That(async () => await Assert.That(collector).HasNotLogged().WithProperty("CanceledAt", CanceledAt))
            .Throws<AssertionException>();
    }

    /// <summary>A mismatch names the expected value's logged text with its full value, and the record's own text
    /// differs from it.</summary>
    [Test]
    public async Task Mismatch_ShowsTheLoggedFormAndTheFullValue(CancellationToken cancellationToken)
    {
        cancellationToken.ThrowIfCancellationRequested();
        var collector = OneCancellation();
        var later = CanceledAt.AddSeconds(1);

        AssertionException? exception = null;
        try
        {
            await Assert.That(collector).HasLogged().WithProperty("CanceledAt", later).Once();
        }
        catch (AssertionException caught)
        {
            exception = caught;
        }

        await Assert.That(exception!.Message).Contains(
            "matching: CanceledAt = 11/30/2026 14:05:07 +00:00 (logged form of 2026-11-30T14:05:07.1230000+00:00)", StringComparison.Ordinal);
        await Assert.That(exception.Message).Contains("props: CanceledAt=11/30/2026 14:05:06 +00:00", StringComparison.Ordinal);
    }
}
