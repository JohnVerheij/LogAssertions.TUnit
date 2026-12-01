using System;
using System.Collections.Generic;
using System.Diagnostics.CodeAnalysis;
using System.Globalization;
using System.Threading;
using System.Threading.Tasks;
using LogAssertions;
using Microsoft.Extensions.Logging;
using Microsoft.Extensions.Logging.Testing;

namespace LogAssertions.Tests;

/// <summary>
/// Pins <c>WithProperty&lt;T&gt;(key, value)</c> comparing as logged (v0.18.0): a record stores a value as invariant text
/// with no format, which loses the fraction of a second of a <see cref="DateTimeOffset"/> or <see cref="DateTime"/>, the
/// kind of a <see cref="DateTime"/>, and the seconds of a <see cref="TimeOnly"/>; such a value matches at that precision,
/// the failure shows the full value next to the logged one, and every other common type keeps its exact equality.
/// </summary>
[Timeout(10_000)]
[NotInParallel(nameof(CultureInfo))]
internal sealed class LoggedValueTests
{
    /// <summary>A moment with milliseconds, as <c>TimeProvider.GetUtcNow()</c> gives one.</summary>
    private static readonly DateTimeOffset Moment = new(2026, 11, 30, 14, 5, 6, 123, TimeSpan.Zero);

    /// <summary>Logs a moment with the format <c>O</c> in the template.</summary>
    private static readonly Action<ILogger, DateTimeOffset, Exception?> LogFormatted =
        LoggerMessage.Define<DateTimeOffset>(LogLevel.Information, new EventId(1, "Formatted"), "At {At:O}");

    /// <summary>Logs a moment as a text the caller wrote.</summary>
    private static readonly Action<ILogger, string, Exception?> LogText =
        LoggerMessage.Define<string>(LogLevel.Information, new EventId(2, "Text"), "At {At}");

    /// <summary>Logs one record with the property <c>V</c> set to <paramref name="value"/>, as <c>FakeLogger</c> stores
    /// it, and returns the record.</summary>
    /// <param name="value">The value.</param>
    /// <returns>The record.</returns>
    private static FakeLogRecord Logged(object? value)
    {
        FakeLogCollector collector = new();
        List<KeyValuePair<string, object?>> state = [new("V", value)];
        new FakeLogger(collector).Log(LogLevel.Information, default, state, null, static (_, _) => "m");
        return collector.LatestRecord;
    }

    /// <summary>Returns whether <c>WithProperty&lt;T&gt;("V", expected)</c> matches the record of
    /// <paramref name="logged"/>.</summary>
    /// <typeparam name="T">The value type.</typeparam>
    /// <param name="logged">The value the record was logged with.</param>
    /// <param name="expected">The expected value.</param>
    /// <returns>Whether the filter matches.</returns>
    private static bool Matches<T>(object? logged, T expected)
        where T : IParsable<T>
        => LogFilter.WithProperty("V", expected).Matches(Logged(logged));

    /// <summary>A format in the template, such as <c>{At:O}</c>, formats the message, not the stored value: the record
    /// keeps the moment without its fraction of a second. Logging the value as the text that keeps it, and comparing that
    /// text, pins the full value.</summary>
    [Test]
    public async Task TemplateFormat_FormatsTheMessageNotTheStoredValue(CancellationToken cancellationToken)
    {
        cancellationToken.ThrowIfCancellationRequested();
        FakeLogCollector collector = new();
        FakeLogger logger = new(collector);
        var full = Moment.ToString("O", CultureInfo.InvariantCulture);
        LogFormatted(logger, Moment, null);
        LogText(logger, full, null);
        var formatted = collector.GetSnapshot()[0];

        await Assert.That(formatted.Message).IsEqualTo("At " + full);
        await Assert.That(formatted.GetStructuredStateValue("At")).IsEqualTo("11/30/2026 14:05:06 +00:00");
        await Assert.That(LogFilter.WithProperty("At", full).Matches(formatted)).IsFalse();
        await Assert.That(LogFilter.WithProperty("At", full).Matches(collector.LatestRecord)).IsTrue();
    }

    /// <summary>The lossy types: the record keeps no fraction of a second, no kind, no seconds of a time of day, and a
    /// value equal at that precision matches; a value outside it does not.</summary>
    [Test]
    public async Task LossyTypes_MatchAtTheLoggedPrecision(CancellationToken cancellationToken)
    {
        cancellationToken.ThrowIfCancellationRequested();
        var utc = new DateTime(2026, 11, 30, 14, 5, 6, 123, DateTimeKind.Utc);
        var local = new DateTime(2026, 11, 30, 14, 5, 6, 123, DateTimeKind.Local);

        await Assert.That(Logged(Moment).GetStructuredStateValue("V")).IsEqualTo("11/30/2026 14:05:06 +00:00");
        await Assert.That(Logged(utc).GetStructuredStateValue("V")).IsEqualTo("11/30/2026 14:05:06");
        await Assert.That(Logged(local).GetStructuredStateValue("V")).IsEqualTo("11/30/2026 14:05:06");
        await Assert.That(Logged(new TimeOnly(14, 5, 6, 123)).GetStructuredStateValue("V")).IsEqualTo("14:05");

        await Assert.That(Matches(Moment, Moment)).IsTrue();
        await Assert.That(Matches(Moment, Moment.AddMilliseconds(500))).IsTrue();
        await Assert.That(Matches(Moment, Moment.AddSeconds(1))).IsFalse();
        await Assert.That(Matches(Moment, Moment.ToOffset(TimeSpan.FromHours(1)))).IsTrue();
        await Assert.That(Matches(Moment, Moment.AddMilliseconds(500).ToOffset(TimeSpan.FromHours(-5)))).IsTrue();
        await Assert.That(Matches(Moment, Moment.AddSeconds(1).ToOffset(TimeSpan.FromHours(1)))).IsFalse();
        await Assert.That(Matches(utc, utc)).IsTrue();
        await Assert.That(Matches(utc, local)).IsTrue();
        await Assert.That(Matches(new TimeOnly(14, 5, 6, 123), new TimeOnly(14, 5, 59))).IsTrue();
        await Assert.That(Matches(new TimeOnly(14, 5, 6, 123), new TimeOnly(14, 6))).IsFalse();
    }

    /// <summary>The lossless types keep their exact equality: the record's text parses back to the value, and a value that
    /// differs in its last digit does not match.</summary>
    [Test]
    public async Task LosslessTypes_KeepExactEquality(CancellationToken cancellationToken)
    {
        cancellationToken.ThrowIfCancellationRequested();

        await Assert.That(Matches(TimeSpan.FromMilliseconds(1234.5), TimeSpan.FromMilliseconds(1234.5))).IsTrue();
        await Assert.That(Matches(TimeSpan.FromMilliseconds(1234.5), TimeSpan.FromMilliseconds(1234.6))).IsFalse();
        await Assert.That(Matches(0.1 + 0.2, 0.1 + 0.2)).IsTrue();
        await Assert.That(Matches(0.1 + 0.2, 0.3)).IsFalse();
        await Assert.That(Matches(1.1f, 1.1f)).IsTrue();
        await Assert.That(Matches((Half)1.1, (Half)1.1)).IsTrue();
        await Assert.That(Matches(1234.5m, 1234.5m)).IsTrue();
        await Assert.That(Matches(1234.5m, 1234.50m)).IsTrue();
        await Assert.That(Matches(new DateOnly(2026, 11, 30), new DateOnly(2026, 11, 30))).IsTrue();
        await Assert.That(Matches(Guid.Empty, Guid.Empty)).IsTrue();
        await Assert.That(Matches(12345678901234567890UL, 12345678901234567890UL)).IsTrue();
        await Assert.That(Matches(null, 1)).IsFalse();
    }

    /// <summary>The description shows the logged text, and, when that text loses part of a date or time, the full value in
    /// the round-trip format; for any other lossy type it says the text is the logged form.</summary>
    [Test]
    public async Task Description_ShowsTheFullValueWhenTheLoggedTextLosesPart(CancellationToken cancellationToken)
    {
        cancellationToken.ThrowIfCancellationRequested();

        await Assert.That(LogFilter.WithProperty("CanceledAt", Moment).Description)
            .IsEqualTo("CanceledAt = 11/30/2026 14:05:06 +00:00 (logged form of 2026-11-30T14:05:06.1230000+00:00)");
        await Assert.That(LogFilter.WithProperty("At", new DateTimeOffset(2026, 11, 30, 14, 5, 6, TimeSpan.Zero)).Description)
            .IsEqualTo("At = 11/30/2026 14:05:06 +00:00");
        await Assert.That(LogFilter.WithProperty("At", new DateTime(2026, 11, 30, 14, 5, 6, 123, DateTimeKind.Utc)).Description)
            .IsEqualTo("At = 11/30/2026 14:05:06 (logged form of 2026-11-30T14:05:06.1230000Z)");
        await Assert.That(LogFilter.WithProperty("T", new TimeOnly(14, 5, 6, 123)).Description)
            .IsEqualTo("T = 14:05 (logged form of 14:05:06.1230000)");
        await Assert.That(LogFilter.WithProperty("N", 42).Description).IsEqualTo("N = 42");
        await Assert.That(LogFilter.WithProperty("S", "text").Description).IsEqualTo("S = \"text\"");
        await Assert.That(LogFilter.WithProperty("S", (string?)null).Description).IsEqualTo("S = null");
        await Assert.That(LogFilter.WithProperty("R", new Rounded(1.26)).Description).IsEqualTo("R = 1.3 (logged form)");
        await Assert.That(LogFilter.WithProperty("R", (Rounded?)null!).Description).IsEqualTo("R = null");
    }

    /// <summary>A type whose logged text loses part of the value, other than a date or time, also matches as logged.</summary>
    [Test]
    public async Task OtherLossyType_MatchesAsLogged(CancellationToken cancellationToken)
    {
        cancellationToken.ThrowIfCancellationRequested();

        await Assert.That(Matches(new Rounded(1.26), new Rounded(1.31))).IsTrue();
        await Assert.That(Matches(new Rounded(1.26), new Rounded(1.21))).IsFalse();
        await Assert.That(Matches(new Rounded(1.26), (Rounded?)null!)).IsFalse();
    }

    /// <summary>The predicate overload sees the value parsed from the logged text: no fraction of a second.</summary>
    [Test]
    public async Task Predicate_SeesTheLoggedPrecision(CancellationToken cancellationToken)
    {
        cancellationToken.ThrowIfCancellationRequested();

        await Assert.That(LogFilter.WithProperty<DateTimeOffset>("V", static value => value.Millisecond == 0).Matches(Logged(Moment))).IsTrue();
    }

    /// <summary>The record's text and the expected value's text are both invariant, so the current culture changes
    /// nothing.</summary>
    [Test]
    public async Task CurrentCulture_ChangesNothing(CancellationToken cancellationToken)
    {
        cancellationToken.ThrowIfCancellationRequested();
        var previous = CultureInfo.CurrentCulture;
        CultureInfo.CurrentCulture = new CultureInfo("nl-NL");
        try
        {
            await Assert.That(Matches(1234.5m, 1234.5m)).IsTrue();
            await Assert.That(Matches(Moment, Moment)).IsTrue();
            await Assert.That(LogFilter.WithProperty("Amount", 1234.5m).Description).IsEqualTo("Amount = 1234.5");
        }
        finally
        {
            CultureInfo.CurrentCulture = previous;
        }
    }

    /// <summary>A value whose text keeps one decimal: lossy, and not a date or time.</summary>
    /// <param name="Value">The value.</param>
    private sealed record Rounded(double Value) : IParsable<Rounded>, IFormattable
    {
        /// <inheritdoc/>
        public static Rounded Parse(string s, IFormatProvider? provider) => new(double.Parse(s, provider));

        /// <inheritdoc/>
        public static bool TryParse([NotNullWhen(true)] string? s, IFormatProvider? provider, [MaybeNullWhen(false)] out Rounded result)
        {
            result = double.TryParse(s, NumberStyles.Float, provider, out var value) ? new Rounded(value) : null;
            return result is not null;
        }

        /// <inheritdoc/>
        public string ToString(string? format, IFormatProvider? formatProvider) => Math.Round(Value, 1).ToString(formatProvider);

        /// <inheritdoc/>
        public override string ToString() => ToString(null, CultureInfo.InvariantCulture);
    }
}
