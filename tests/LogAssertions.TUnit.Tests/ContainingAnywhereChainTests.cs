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

/// <summary>
/// Pins <c>ContainingAnywhere</c> on the chain (v0.18.0): the secret check that <c>Containing</c> misses, its expression
/// text, its filter description, and the line under each listed record of a failure that says where the substring was
/// found.
/// </summary>
[Category("Smoke")]
[Timeout(10_000)]
internal sealed class ContainingAnywhereChainTests
{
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

    /// <summary>A secret logged in a scope escapes <c>Containing</c>, not <c>ContainingAnywhere</c>; the failure names the
    /// call, what the filter searched, and, under the record, where it found the secret.</summary>
    [Test]
    public async Task SecretInScope_IsFoundAndLocated(CancellationToken cancellationToken)
    {
        cancellationToken.ThrowIfCancellationRequested();
        FakeLogCollector collector = new();
        FakeLogger logger = new(collector, "Auth");
        using (logger.BeginScope(new Dictionary<string, object?>(StringComparer.Ordinal) { ["Token"] = "hunter2" }))
            DirectLog.Write(logger, "signed in");

        await Assert.That(collector).HasNotLogged().Containing("hunter2", StringComparison.Ordinal);
        await Assert.That(collector).HasLogged().ContainingAnywhere("hunter2", StringComparison.Ordinal).Once();

        var exception = await CatchAsync(async () => await Assert.That(collector).HasNotLogged().ContainingAnywhere("hunter2", StringComparison.Ordinal));

        var message = exception!.Message.ReplaceLineEndings("\n");
        await Assert.That(message).Contains(".ContainingAnywhere(\"hunter2\", Ordinal)", StringComparison.Ordinal);
        await Assert.That(message).Contains(
            "matching: Message, property values, scopes or exception messages contain \"hunter2\" (Ordinal)", StringComparison.Ordinal);
        await Assert.That(message).Contains(
            "  [info] Auth: signed in\n    scope: Token=hunter2\n    found \"hunter2\" in: scope value Token\n", StringComparison.Ordinal);
    }

    /// <summary>A hit in an inner exception, which the default record lines do not show, is named with its type and
    /// depth; a record without the substring gets no line.</summary>
    [Test]
    public async Task InnerExceptionHit_IsNamed(CancellationToken cancellationToken)
    {
        cancellationToken.ThrowIfCancellationRequested();
        FakeLogCollector collector = new();
        FakeLogger logger = new(collector, "Db");
        DirectLog.Write(logger, "noise");
        logger.Log(LogLevel.Error, default, "query failed", new InvalidOperationException("outer", new FormatException("password=hunter2")), static (state, _) => state);

        var exception = await CatchAsync(async () => await Assert.That(collector).HasNotLogged().ContainingAnywhere("hunter2", StringComparison.Ordinal));

        var message = exception!.Message.ReplaceLineEndings("\n");
        await Assert.That(message).Contains(
            "    exception: InvalidOperationException: outer\n    found \"hunter2\" in: exception FormatException (inner, depth 1)\n", StringComparison.Ordinal);
        await Assert.That(message).Contains("  [info] Db: noise\n  [fail]", StringComparison.Ordinal);
    }

    /// <summary>The line follows every listing: a count failure and an absence failure whose older match is listed on its
    /// own (v0.18.0 for a count), a sequence failure,
    /// and a substring inside <c>MatchingAny</c>; a negated substring gets none.</summary>
    [Test]
    public async Task EveryListing_NamesWhereItFoundTheSubstring(CancellationToken cancellationToken)
    {
        cancellationToken.ThrowIfCancellationRequested();
        FakeLogCollector collector = new();
        FakeLogger logger = new(collector, "Auth");
        List<KeyValuePair<string, object?>> state = [new("Password", "hunter2")];
        logger.Log(LogLevel.Information, default, state, null, static (_, _) => "signed in");
        for (var i = 0; i < 55; i++)
            DirectLog.Write(logger, string.Create(CultureInfo.InvariantCulture, $"noise {i}"));
        const string Found = "found \"hunter2\" in: property Password";

        var count = await CatchAsync(async () => await Assert.That(collector).HasLogged().ContainingAnywhere("hunter2", StringComparison.Ordinal).Exactly(2));
        var older = await CatchAsync(async () => await Assert.That(collector).HasNotLogged().ContainingAnywhere("hunter2", StringComparison.Ordinal));
        var sequence = await CatchAsync(async () => await Assert.That(collector).HasLoggedSequence()
            .Containing("noise 54", StringComparison.Ordinal).Then().ContainingAnywhere("hunter2", StringComparison.Ordinal));
        var any = await CatchAsync(async () => await Assert.That(collector).HasNotLogged()
            .MatchingAny(LogFilter.ContainingAnywhere("hunter2", StringComparison.Ordinal), LogFilter.Containing("absent", StringComparison.Ordinal)));
        var all = await CatchAsync(async () => await Assert.That(collector).HasNotLogged()
            .MatchingAll(LogFilter.ContainingAnywhere("hunter2", StringComparison.Ordinal)));
        var negated = await CatchAsync(async () => await Assert.That(collector).HasNotLogged()
            .Not(LogFilter.ContainingAnywhere("hunter2", StringComparison.Ordinal)).Containing("noise 54", StringComparison.Ordinal));

        await Assert.That(count!.Message).Contains("1 record(s) matched", StringComparison.Ordinal);
        await Assert.That(count.Message).Contains("Matching records (1 of 56 captured):", StringComparison.Ordinal);
        await Assert.That(count.Message).Contains(Found, StringComparison.Ordinal);
        await Assert.That(older!.Message).Contains("Matching records (1 of 56 captured):", StringComparison.Ordinal);
        await Assert.That(older.Message).Contains(Found, StringComparison.Ordinal);
        await Assert.That(sequence!.Message).DoesNotContain(Found, StringComparison.Ordinal);
        await Assert.That(any!.Message).Contains(Found, StringComparison.Ordinal);
        await Assert.That(all!.Message).Contains(Found, StringComparison.Ordinal);
        await Assert.That(negated!.Message).DoesNotContain("found \"", StringComparison.Ordinal);
    }

    /// <summary>A sequence names where it found the substring of any of its steps, also when the record is among the last
    /// 50 it lists.</summary>
    [Test]
    public async Task SequenceListing_NamesTheSubstringOfItsSteps(CancellationToken cancellationToken)
    {
        cancellationToken.ThrowIfCancellationRequested();
        FakeLogCollector collector = new();
        FakeLogger logger = new(collector, "Auth");
        DirectLog.Write(logger, "token hunter2");

        var exception = await CatchAsync(async () => await Assert.That(collector).HasLoggedSequence()
            .ContainingAnywhere("hunter2", StringComparison.Ordinal).Then().Containing("never", StringComparison.Ordinal));

        await Assert.That(exception!.Message).Contains("found \"hunter2\" in: message", StringComparison.Ordinal);
    }

    /// <summary>The expression text escapes a quote in the substring, as the other chain methods do.</summary>
    [Test]
    public async Task ExpressionText_EscapesTheSubstring(CancellationToken cancellationToken)
    {
        cancellationToken.ThrowIfCancellationRequested();
        FakeLogCollector collector = new();
        DirectLog.Write(new FakeLogger(collector), "say \"hi\"", LogLevel.Warning);

        var exception = await CatchAsync(async () => await Assert.That(collector).HasNotLogged().ContainingAnywhere("\"hi\"", StringComparison.Ordinal));

        await Assert.That(exception!.Message).Contains(".ContainingAnywhere(\"\\\"hi\\\"\", Ordinal)", StringComparison.Ordinal);
    }
}
