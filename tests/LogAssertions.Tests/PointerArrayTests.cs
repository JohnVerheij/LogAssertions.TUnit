using System;
using System.Collections.Generic;
using System.Text;
using System.Threading;
using System.Threading.Tasks;
using LogAssertions.Render;
using Microsoft.Extensions.Logging;
using Microsoft.Extensions.Logging.Testing;

namespace LogAssertions.Tests;

/// <summary>An array of pointers, whose elements cannot be boxed (enumerating it throws
/// <see cref="NotSupportedException"/>), is read as a value that is not a collection: by its text in a dump or a failure
/// message, as a scope, as a value in a scope and as an item of a scope, and by <c>ContainingAnywhere</c> (v0.19.0). An
/// array of function pointers is told apart by the same test (its element type is no <see cref="object"/>); only unsafe
/// code can create one, which these tests do not use.</summary>
[Timeout(10_000)]
internal sealed class PointerArrayTests
{
    /// <summary>Returns arrays of pointers, of one and of two dimensions, created without unsafe code.</summary>
    /// <returns>The arrays.</returns>
    private static Array[] PointerArrays() =>
    [
        Array.CreateInstance(typeof(int).MakePointerType(), 1),
        Array.CreateInstance(typeof(long).MakePointerType().MakePointerType(), 1, 1),
    ];

    /// <summary>Logs one record with the message <c>m</c> inside <paramref name="scope"/>.</summary>
    /// <param name="scope">The scope state.</param>
    /// <returns>The record.</returns>
    private static FakeLogRecord InScope(object scope) => CollectorInScope(scope).LatestRecord;

    /// <summary>Returns a collector with one record, with the message <c>m</c>, logged inside
    /// <paramref name="scope"/>.</summary>
    /// <param name="scope">The scope state.</param>
    /// <returns>The collector.</returns>
    private static FakeLogCollector CollectorInScope(object scope)
    {
        FakeLogCollector collector = new();
        FakeLogger logger = new(collector, "Category");
        using (logger.BeginScope(scope))
            logger.Log(LogLevel.Information, new EventId(1), "m", null, static (state, _) => state);
        return collector;
    }

    /// <summary>Writes <paramref name="record"/> as a dump and a failure message write it.</summary>
    /// <param name="record">The record.</param>
    /// <returns>The text.</returns>
    private static string Dump(FakeLogRecord record)
    {
        StringBuilder sb = new();
        LogAssertionRendering.AppendCapturedRecords(sb, [record]);
        return sb.ToString();
    }

    /// <summary>Enumerating such an array throws, which is why it is read by its text: as a scope, as a value under a
    /// key, and as an item of a scope collection.</summary>
    [Test]
    public async Task Dump_PointerArrayScopeValueOrItem_WrittenByItsText(CancellationToken cancellationToken)
    {
        cancellationToken.ThrowIfCancellationRequested();
        foreach (var pointers in PointerArrays())
        {
            var text = pointers.GetType().ToString();

            await Assert.That(() => { foreach (var element in pointers) _ = element; }).Throws<NotSupportedException>();
            await Assert.That(Dump(InScope(pointers))).Contains("scope: " + text, StringComparison.Ordinal);
            await Assert.That(Dump(InScope(new Dictionary<string, object?>(StringComparer.Ordinal) { ["Pointers"] = pointers })))
                .Contains("Pointers=" + text, StringComparison.Ordinal);
            await Assert.That(Dump(InScope(new object[] { "a", pointers }))).Contains("[a, " + text + "]", StringComparison.Ordinal);
        }
    }

    /// <summary><see cref="LogSnapshotRenderer"/> writes a scope and a scope value by their text, never enumerating them, so
    /// such an array is written as it was before v0.19.0.</summary>
    [Test]
    public async Task LogSnapshotRenderer_PointerArrayScopeAndValue_WrittenByTheirText(CancellationToken cancellationToken)
    {
        cancellationToken.ThrowIfCancellationRequested();
        foreach (var pointers in PointerArrays())
        {
            var text = pointers.GetType().ToString();
            var scope = CollectorInScope(pointers);
            var nested = CollectorInScope(new Dictionary<string, object?>(StringComparer.Ordinal) { ["Pointers"] = pointers });

            await Assert.That(LogSnapshotRenderer.Render(scope)).Contains(text, StringComparison.Ordinal);
            await Assert.That(LogSnapshotRenderer.Render(nested)).Contains("Pointers=" + text, StringComparison.Ordinal);
        }
    }

    /// <summary><c>ContainingAnywhere</c> reads such an array as a value that is not a collection: its own text is only its
    /// type name, so nothing in it matches, and the other values of the record are still searched.</summary>
    [Test]
    public async Task ContainingAnywhere_PointerArray_ReadAsAValueThatIsNotACollection(CancellationToken cancellationToken)
    {
        cancellationToken.ThrowIfCancellationRequested();
        foreach (var pointers in PointerArrays())
        {
            var scope = InScope(pointers);
            var nested = InScope(new Dictionary<string, object?>(StringComparer.Ordinal) { ["Pointers"] = pointers, ["Secret"] = "hunter2" });

            await Assert.That(LogFilter.ContainingAnywhere("[]", StringComparison.Ordinal).Matches(scope)).IsFalse();
            await Assert.That(LogFilter.ContainingAnywhere("[]", StringComparison.Ordinal).Matches(nested)).IsFalse();
            await Assert.That(LogFilter.ContainingAnywhere("hunter2", StringComparison.Ordinal).Matches(nested)).IsTrue();
        }
    }
}
