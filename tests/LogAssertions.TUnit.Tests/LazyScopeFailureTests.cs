using System;
using System.Collections;
using System.Collections.Generic;
using System.Collections.Immutable;
using System.Globalization;
using System.Runtime.ExceptionServices;
using System.Threading;
using System.Threading.Tasks;
using Microsoft.Extensions.Logging;
using Microsoft.Extensions.Logging.Testing;
using TUnit.Assertions.Exceptions;

namespace LogAssertions.TUnit.Tests;

/// <summary>
/// Pins that a failing assertion keeps its own failure whatever its records' scopes hold (v0.18.0): a scope that throws
/// when enumerated is not enumerated, nor is a default <c>ImmutableArray&lt;T&gt;</c>, a large array writes 20 items per
/// record, so 50 records with a million-element array give a short message, a long text writes its first 2,000
/// characters, and an endless scope of pairs with a hit ends.
/// </summary>
[Category("Smoke")]
[Timeout(30_000)]
internal sealed class LazyScopeFailureTests
{
    /// <summary>A large array in the scope of every record.</summary>
    private static readonly int[] Large = new int[1_000_000];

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

    /// <summary>A scope whose enumeration throws leaves the assertion's failure as it is.</summary>
    [Test]
    public async Task ThrowingScope_KeepsTheAssertionFailure(CancellationToken cancellationToken)
    {
        cancellationToken.ThrowIfCancellationRequested();
        FakeLogCollector collector = new();
        FakeLogger logger = new(collector, "Db");
        using (logger.BeginScope(new Throwing()))
            DirectLog.Write(logger, "query ran");

        var exception = await CatchAsync(async () => await Assert.That(collector).HasLogged().ContainingAnywhere("absent", StringComparison.Ordinal));

        await Assert.That(exception!.Message).Contains("0 record(s) matched", StringComparison.Ordinal);
        await Assert.That(exception.Message).Contains("[info] Db: query ran", StringComparison.Ordinal);
    }

    /// <summary>A scope that throws anything while its line is written leaves the assertion's failure as it is, and the line
    /// says what it could not read: a pair scope, a collection, a value inside a dictionary, and the text of a scope.</summary>
    [Test]
    public async Task ScopeThatThrowsWhileItIsWritten_KeepsTheAssertionFailure(CancellationToken cancellationToken)
    {
        cancellationToken.ThrowIfCancellationRequested();
        FakeLogCollector collector = new();
        FakeLogger logger = new(collector, "Db");
        using (logger.BeginScope(new ThrowingPairs()))
        using (logger.BeginScope(new ThrowingCollection()))
        using (logger.BeginScope(new Dictionary<string, object?>(StringComparer.Ordinal) { ["Query"] = new ThrowingText() }))
        using (logger.BeginScope(new ThrowingText()))
        using (logger.BeginScope("readable"))
            DirectLog.Write(logger, "query ran");

        var exception = await CatchAsync(async () => await Assert.That(collector).HasLogged().Containing("absent", StringComparison.Ordinal));

        using (Assert.Multiple())
        {
            await Assert.That(exception!.Message).Contains("0 record(s) matched", StringComparison.Ordinal);
            await Assert.That(exception.Message).Contains("[info] Db: query ran", StringComparison.Ordinal);
            await Assert.That(exception.Message).Contains("ThrowingPairs (not readable: NotSupportedException)", StringComparison.Ordinal);
            await Assert.That(exception.Message).Contains("ThrowingCollection (not readable: NotSupportedException)", StringComparison.Ordinal);
            await Assert.That(exception.Message).Contains("Dictionary<string, object> (not readable: FormatException)", StringComparison.Ordinal);
            await Assert.That(exception.Message).Contains("ThrowingText (not readable: FormatException)", StringComparison.Ordinal);
            await Assert.That(exception.Message).Contains("readable" + Environment.NewLine, StringComparison.Ordinal);
        }
    }

    /// <summary>Running out of memory while a scope is written is not hidden.</summary>
    [Test]
    public async Task ScopeThatRunsOutOfMemory_IsNotHidden(CancellationToken cancellationToken)
    {
        cancellationToken.ThrowIfCancellationRequested();
        FakeLogCollector collector = new();
        FakeLogger logger = new(collector, "Db");
        using (logger.BeginScope(new OutOfMemoryText()))
            DirectLog.Write(logger, "query ran");

        await Assert.That(async () => await Assert.That(collector).HasLogged().Containing("absent", StringComparison.Ordinal))
            .Throws<OutOfMemoryException>();
    }

    /// <summary>Fifty records with a million-element array in their scope give a failure message of a few kilobytes.</summary>
    [Test]
    public async Task LargeArrayScope_KeepsTheMessageShort(CancellationToken cancellationToken)
    {
        cancellationToken.ThrowIfCancellationRequested();
        FakeLogCollector collector = new();
        FakeLogger logger = new(collector, "Batch");
        using (logger.BeginScope(Large))
        {
            for (var i = 0; i < 50; i++)
                DirectLog.Write(logger, "item");
        }

        var exception = await CatchAsync(async () => await Assert.That(collector).HasLogged().Containing("absent", StringComparison.Ordinal));

        await Assert.That(exception!.Message).Contains("... (999980 more)]", StringComparison.Ordinal);
        await Assert.That(exception.Message.Length).IsLessThan(20_000);
    }

    /// <summary>A five-million-character text in a scope gives a failure message of a few kilobytes, with the marker of
    /// the characters left out.</summary>
    [Test]
    public async Task HugeScopeText_KeepsTheMessageShort(CancellationToken cancellationToken)
    {
        cancellationToken.ThrowIfCancellationRequested();
        FakeLogCollector collector = new();
        FakeLogger logger = new(collector, "Payload");
        using (logger.BeginScope(new string('x', 5_000_000)))
            DirectLog.Write(logger, "stored");

        var exception = await CatchAsync(async () => await Assert.That(collector).HasLogged().Containing("absent", StringComparison.Ordinal));

        await Assert.That(exception!.Message).Contains("... (4998000 more characters)", StringComparison.Ordinal);
        await Assert.That(exception.Message.Length).IsLessThan(10_000);
    }

    /// <summary>A secret in the first pair of an endless scope fails the assertion and names where it was found, instead of
    /// reading on for the failure message.</summary>
    [Test]
    public async Task EndlessPairScope_FailsWithWhereTheSecretWas(CancellationToken cancellationToken)
    {
        cancellationToken.ThrowIfCancellationRequested();
        FakeLogCollector collector = new();
        FakeLogger logger = new(collector, "Auth");
        using (logger.BeginScope(Endless(first: "hunter2")))
            DirectLog.Write(logger, "signed in");

        var exception = await CatchAsync(async () => await Assert.That(collector).HasNotLogged().ContainingAnywhere("hunter2", StringComparison.Ordinal));

        await Assert.That(exception!.Message).Contains("found \"hunter2\" in: scope value Token", StringComparison.Ordinal);
    }

    /// <summary>An endless scope of pairs without the secret makes the assertion throw, naming the scope, instead of
    /// reading on forever, on <c>HasNotLogged</c> and in the wait of <c>WillLog</c>: the pairs it did not read never pass
    /// as free of the secret.</summary>
    [Test]
    public async Task EndlessPairScope_WithoutTheSecret_ThrowsInsteadOfHanging(CancellationToken cancellationToken)
    {
        FakeLogCollector collector = new();
        FakeLogger logger = new(collector, "Auth");
        using (logger.BeginScope(Endless(first: "x")))
            DirectLog.Write(logger, "signed in");

        var unended = await Assert.That(async () => await Assert.That(collector).HasNotLogged().ContainingAnywhere("hunter2", StringComparison.Ordinal))
            .Throws<InvalidOperationException>();
        var waited = await Assert.That(async () => await Assert.That(collector).WillLog(TimeSpan.FromSeconds(20), cancellationToken).ContainingAnywhere("hunter2", StringComparison.Ordinal))
            .Throws<InvalidOperationException>();

        await Assert.That(unended!.Message).StartsWith("ContainingAnywhere found no \"hunter2\" in the first 1,000,000 pairs", StringComparison.Ordinal);
        await Assert.That(waited!.Message).IsEqualTo(unended.Message);
    }

    /// <summary>A secret in the message of a record with an endless scope without it fails the assertion and names where
    /// it was found, with a note on the scope not read to its end.</summary>
    [Test]
    public async Task SecretInTheMessage_WithAnEndlessScope_FailsWithWhereItWas(CancellationToken cancellationToken)
    {
        cancellationToken.ThrowIfCancellationRequested();
        FakeLogCollector collector = new();
        FakeLogger logger = new(collector, "Auth");
        using (logger.BeginScope(Endless(first: "x")))
            DirectLog.Write(logger, "token hunter2");

        var exception = await CatchAsync(async () => await Assert.That(collector).HasNotLogged().ContainingAnywhere("hunter2", StringComparison.Ordinal));

        await Assert.That(exception!.Message)
            .Contains("found \"hunter2\" in: message, ... (a scope that is not materialized was read up to 1,000,000 pairs)", StringComparison.Ordinal);
    }

    /// <summary>A default <c>ImmutableArray&lt;T&gt;</c> in a scope, which throws already when its count is read, leaves
    /// the assertion's failure as it is.</summary>
    [Test]
    public async Task DefaultImmutableArrayScope_KeepsTheAssertionFailure(CancellationToken cancellationToken)
    {
        cancellationToken.ThrowIfCancellationRequested();
        FakeLogCollector collector = new();
        FakeLogger logger = new(collector, "Batch");
        using (logger.BeginScope(default(ImmutableArray<string>)))
        using (logger.BeginScope(new Dictionary<string, object?>(StringComparer.Ordinal) { ["ids"] = default(ImmutableArray<string>) }))
            DirectLog.Write(logger, "item");

        var exception = await CatchAsync(async () => await Assert.That(collector).HasLogged().Containing("absent", StringComparison.Ordinal));

        await Assert.That(exception!.Message).Contains("0 record(s) matched", StringComparison.Ordinal);
        await Assert.That(exception.Message).Contains("[info] Batch: item", StringComparison.Ordinal);
    }

    /// <summary>Returns pairs without end, the first one <c>Token</c> with <paramref name="first"/> as its value, every
    /// other value <c>x</c>.</summary>
    /// <param name="first">The value of the first pair.</param>
    /// <returns>The pairs.</returns>
    private static IEnumerable<KeyValuePair<string, object?>> Endless(string first)
    {
        yield return new("Token", first);
        for (var i = 0; i < int.MaxValue; i++)
            yield return new("k" + i.ToString(CultureInfo.InvariantCulture), "x");
    }

    /// <summary>A pair scope of the test's own whose enumerator throws.</summary>
    private sealed class ThrowingPairs : IReadOnlyCollection<KeyValuePair<string, object?>>
    {
        /// <inheritdoc/>
        public int Count => 1;

        /// <inheritdoc/>
        public IEnumerator<KeyValuePair<string, object?>> GetEnumerator() => throw new NotSupportedException("no enumeration");

        /// <inheritdoc/>
        IEnumerator IEnumerable.GetEnumerator() => GetEnumerator();
    }

    /// <summary>A collection of the test's own whose enumerator throws.</summary>
    private sealed class ThrowingCollection : IReadOnlyCollection<object?>
    {
        /// <inheritdoc/>
        public int Count => 1;

        /// <inheritdoc/>
        public IEnumerator<object?> GetEnumerator() => throw new NotSupportedException("no enumeration");

        /// <inheritdoc/>
        IEnumerator IEnumerable.GetEnumerator() => GetEnumerator();
    }

    /// <summary>A value whose text runs out of memory, thrown as it is: what a too large allocation throws differs per
    /// runtime.</summary>
    private sealed class OutOfMemoryText
    {
        /// <inheritdoc/>
        public override string ToString()
        {
            ExceptionDispatchInfo.Throw(Activator.CreateInstance<OutOfMemoryException>());
            return string.Empty;
        }
    }

    /// <summary>A value whose text cannot be written.</summary>
    private sealed class ThrowingText
    {
        /// <inheritdoc/>
        public override string ToString() => Unwritable();

        /// <summary>Throws.</summary>
        /// <returns>Never.</returns>
        private static string Unwritable() => throw new FormatException("no text");
    }

    /// <summary>A sequence whose enumeration throws, as a disposed query does.</summary>
    private sealed class Throwing : IEnumerable
    {
        /// <inheritdoc/>
        public IEnumerator GetEnumerator() => throw new ObjectDisposedException("query");
    }
}
