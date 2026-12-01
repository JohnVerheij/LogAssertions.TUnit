using System;
using System.Collections.Generic;
using System.Globalization;

namespace LogAssertions;

/// <summary>
/// A value as a captured record stores it. <c>FakeLogger</c> keeps each structured value as text, written with the
/// invariant culture and no format (<c>IFormattable.ToString(null, CultureInfo.InvariantCulture)</c>), so the text of a
/// <see cref="DateTimeOffset"/> or <see cref="DateTime"/> has no fraction of a second, that of a <see cref="DateTime"/> no
/// kind, and that of a <see cref="TimeOnly"/> no seconds.
/// </summary>
internal static class LoggedValue
{
    /// <summary>Returns the text a record stores for <paramref name="value"/>, or <see langword="null"/> for
    /// <see langword="null"/>.</summary>
    /// <typeparam name="T">The value type.</typeparam>
    /// <param name="value">The value.</param>
    /// <returns>The stored text.</returns>
    internal static string? Of<T>(T value) => value is null ? null : Convert.ToString(value, CultureInfo.InvariantCulture);

    /// <summary>Returns a matcher for <paramref name="value"/> as a record stores it: a stored text matches when it is the
    /// text a record stores for the value, or parses (invariant culture) to a value equal to the value itself or to the
    /// value read back from its own stored text. The last case keeps the logged precision for a value whose text depends
    /// on more than the compared quantity: a <see cref="DateTimeOffset"/> with milliseconds in another offset matches the
    /// record of the same second.</summary>
    /// <typeparam name="T">The value type.</typeparam>
    /// <param name="value">The expected value.</param>
    /// <returns>The matcher over a record's stored text (<see langword="null"/> when the record has none).</returns>
    internal static Func<string?, bool> Matcher<T>(T value)
        where T : IParsable<T>
    {
        var logged = Of(value);
        var hasRoundTrip = T.TryParse(logged, CultureInfo.InvariantCulture, out var roundTrip);
        return stored => stored is not null
            && (string.Equals(stored, logged, StringComparison.Ordinal)
                || (T.TryParse(stored, CultureInfo.InvariantCulture, out var parsed)
                    && (EqualityComparer<T>.Default.Equals(parsed, value) || (hasRoundTrip && EqualityComparer<T>.Default.Equals(parsed, roundTrip)))));
    }

    /// <summary>Describes an expected value for a failure: the text a record stores for it and, when that text loses part
    /// of a date or time, the full value in the round-trip format, so a mismatch never shows two texts that look the
    /// same.</summary>
    /// <typeparam name="T">The value type.</typeparam>
    /// <param name="value">The expected value.</param>
    /// <returns>The description.</returns>
    internal static string Describe<T>(T value)
        where T : IParsable<T>
    {
        if (Of(value) is not { } logged)
            return "null";

        if (T.TryParse(logged, CultureInfo.InvariantCulture, out var back) && EqualityComparer<T>.Default.Equals(back, value))
            return logged;

        return value is (DateTime or DateTimeOffset or TimeOnly) and IFormattable dateOrTime
            ? logged + " (logged form of " + dateOrTime.ToString("O", CultureInfo.InvariantCulture) + ")"
            : logged + " (logged form)";
    }
}
