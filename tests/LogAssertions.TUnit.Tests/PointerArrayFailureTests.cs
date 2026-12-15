using System;
using System.Collections.Generic;
using System.Threading;
using System.Threading.Tasks;
using LogAssertions;
using Microsoft.Extensions.Logging;
using Microsoft.Extensions.Logging.Testing;
using TUnit.Assertions.Exceptions;

namespace LogAssertions.TUnit.Tests;

/// <summary>A record with an array of pointers in its scopes, whose elements cannot be boxed (enumerating it throws
/// <see cref="NotSupportedException"/>): a failure lists it, writing the array by its text, and
/// <c>ContainingAnywhere</c> reads it as a value that is not a collection (v0.19.0). A property value never holds such
/// an array: <c>FakeLogger</c> stores each property value as text, and throws for this one while it logs.</summary>
[Timeout(10_000)]
internal sealed class PointerArrayFailureTests
{
    /// <summary>The text of an <c>int*[]</c>.</summary>
    private const string PointersText = "System.Int32*[]";

    /// <summary>Logs one record with an <c>int*[]</c> as its scope, as a value in a second scope next to the text
    /// <c>hunter2</c>, and as an item of a third.</summary>
    /// <returns>The collector.</returns>
    private static FakeLogCollector Logged()
    {
        var pointers = Array.CreateInstance(typeof(int).MakePointerType(), 1);
        FakeLogCollector collector = new();
        FakeLogger logger = new(collector, "Category");
        using (logger.BeginScope(pointers))
        using (logger.BeginScope(new Dictionary<string, object?>(StringComparer.Ordinal) { ["Nested"] = pointers, ["Secret"] = "hunter2" }))
        using (logger.BeginScope(new List<object> { "a", pointers }))
            DirectLog.Write(logger, "m");
        return collector;
    }

    /// <summary>A failure that lists the record reports the failure, with the array written by its text as the scope, as
    /// the value in a scope and as the item of a scope.</summary>
    [Test]
    public async Task HasLogged_RecordWithPointerArrays_ReportsTheFailure(CancellationToken cancellationToken)
    {
        cancellationToken.ThrowIfCancellationRequested();
        var collector = Logged();

        var failure = await CatchAsync(async () => await Assert.That(collector).HasLogged().AtLevel(LogLevel.Error));

        await Assert.That(failure!.Message).Contains("but 0 record(s) matched", StringComparison.Ordinal);
        await Assert.That(failure.Message).Contains(
            "scope: " + PointersText + " | Nested=" + PointersText + ", Secret=hunter2 | [a, " + PointersText + "]", StringComparison.Ordinal);
    }

    /// <summary><c>ContainingAnywhere</c> reads the array as a value that is not a collection (its own text is only its
    /// type name, so nothing in it matches) and searches the other values of the record.</summary>
    [Test]
    public async Task ContainingAnywhere_RecordWithPointerArrays_SearchesTheRest(CancellationToken cancellationToken)
    {
        cancellationToken.ThrowIfCancellationRequested();
        var collector = Logged();

        await Assert.That(collector).HasLogged().ContainingAnywhere("hunter2", StringComparison.Ordinal).Once();
        await Assert.That(collector).HasNotLogged().ContainingAnywhere("[]", StringComparison.Ordinal);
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
