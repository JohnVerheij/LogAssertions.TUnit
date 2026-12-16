using System;
using System.Collections.Generic;
using System.Globalization;
using System.Linq;
using System.Runtime.CompilerServices;
using System.Text;
using Microsoft.Extensions.Logging;
using Microsoft.Extensions.Logging.Testing;

namespace LogAssertions;

/// <summary>
/// Shared helpers for rendering captured log records into human-readable text. Used both by
/// the assertion classes (failure-message snapshot rendering) and by the
/// <c>FakeLogCollectorInspectionExtensions.DumpTo</c> extension.
/// </summary>
/// <remarks>
/// The rendering format is documented as <b>not stable</b>; see the README "Stability
/// intent (pre-1.0)" section. Tests should not pin exact failure-message text: pin filter
/// match counts and broad markers (e.g. <c>"[warn]"</c>) only.
/// </remarks>
public static class LogAssertionRendering
{
    /// <summary>
    /// Magic key used by Microsoft.Extensions.Logging to surface the original (pre-substitution)
    /// message template in the structured-state list (e.g. <c>"Order {OrderId} processed"</c>).
    /// </summary>
    internal const string OriginalFormatKey = "{OriginalFormat}";

    /// <summary>The most records a failure message shows: the latest ones, after a line that counts the earlier ones.
    /// Explicit dumps are not capped.</summary>
    internal const int FailureRecordLimit = 50;

    /// <summary>The most items or pairs a scope line writes of one collection, then <c>... (N more)</c>. A search reads
    /// them all.</summary>
    internal const int ScopeItemLimit = 20;

    /// <summary>The most characters a failure or dump writes of one text (a message, a property value, a scope value or
    /// text, an exception message), then <c>... (N more characters)</c>. A search reads every character.</summary>
    internal const int TextLimit = 2_000;

    /// <summary>
    /// Appends the captured-records section to <paramref name="sb"/>: one summary line per
    /// record (<c>[lvl] category: message</c>) followed by indented detail lines for any
    /// structured properties, active scopes, and exception (when present). Equivalent to
    /// <see cref="AppendCapturedRecords(StringBuilder, IReadOnlyList{FakeLogRecord}, DumpVerbosity)"/>
    /// with <see cref="DumpVerbosity.Default"/>.
    /// </summary>
    /// <param name="sb">The target string builder.</param>
    /// <param name="snapshot">All captured records.</param>
    /// <exception cref="ArgumentNullException">A required argument is <see langword="null"/>.</exception>
    public static void AppendCapturedRecords(StringBuilder sb, IReadOnlyList<FakeLogRecord> snapshot)
        => AppendCapturedRecords(sb, snapshot, DumpVerbosity.Default);

    /// <summary>Verbosity-controlled overload of <see cref="AppendCapturedRecords(StringBuilder, IReadOnlyList{FakeLogRecord})"/>.</summary>
    /// <param name="sb">The target string builder.</param>
    /// <param name="snapshot">All captured records.</param>
    /// <param name="verbosity">How much detail to render per record. See
    /// <see cref="DumpVerbosity"/> for the contract of each level.</param>
    /// <exception cref="ArgumentNullException">A required argument is <see langword="null"/>.</exception>
    public static void AppendCapturedRecords(StringBuilder sb, IReadOnlyList<FakeLogRecord> snapshot, DumpVerbosity verbosity)
    {
        ArgumentNullException.ThrowIfNull(sb);
        ArgumentNullException.ThrowIfNull(snapshot);
        AppendRecords(sb, snapshot, 0, verbosity, withTimestamps: false);
    }

    /// <summary>
    /// Renders <paramref name="headline"/>, a blank line, the total count, and the records (the last
    /// <see cref="FailureRecordLimit"/>, as <see cref="AppendFailureRecords"/> writes them): the body of a failure message
    /// and of a canceled wait's message.
    /// </summary>
    /// <param name="headline">The first line, for example <c>0 record(s) matched</c>.</param>
    /// <param name="records">All captured records, oldest first.</param>
    /// <param name="notes">Lines to add under a record, or <see langword="null"/>.</param>
    /// <returns>The multi-line text.</returns>
    internal static string WithCapturedRecords(
        string headline, IReadOnlyList<FakeLogRecord> records, Func<FakeLogRecord, IEnumerable<string>>? notes = null)
    {
        StringBuilder sb = new();
        sb.Append(headline)
            .AppendLine()
            .AppendLine()
            .Append(CultureInfo.InvariantCulture, $"Captured records ({records.Count} total):")
            .AppendLine();

        AppendFailureRecords(sb, records, notes);
        return sb.ToString();
    }

    /// <summary>
    /// Appends the records section of a failure message: the last <see cref="FailureRecordLimit"/> records of
    /// <paramref name="records"/>, in the format of
    /// <see cref="AppendCapturedRecords(StringBuilder, IReadOnlyList{FakeLogRecord}, DumpVerbosity)"/>, after one line
    /// <c>(N earlier record(s) not shown)</c> when there are more. A long run's collector can hold thousands of
    /// records; the latest ones are the context of a failure.
    /// </summary>
    /// <param name="sb">The target string builder.</param>
    /// <param name="records">The records, oldest first.</param>
    /// <param name="notes">Lines to add under a record, or <see langword="null"/>.</param>
    internal static void AppendFailureRecords(
        StringBuilder sb, IReadOnlyList<FakeLogRecord> records, Func<FakeLogRecord, IEnumerable<string>>? notes = null)
    {
        var start = Math.Max(0, records.Count - FailureRecordLimit);
        if (start > 0)
        {
            sb.Append("  (").Append(start).AppendLine(" earlier record(s) not shown)");
        }

        AppendRecords(sb, records, start, DumpVerbosity.Default, withTimestamps: false, notes);
    }

    /// <summary>
    /// Appends the records of <paramref name="records"/> from index <paramref name="start"/> on, in the format of
    /// <see cref="AppendCapturedRecords(StringBuilder, IReadOnlyList{FakeLogRecord}, DumpVerbosity)"/>, optionally
    /// with each record's timestamp (UTC, <c>HH:mm:ss.fff</c>) before its level. Writes <c>(no records)</c> when
    /// there are none from <paramref name="start"/> on.
    /// </summary>
    /// <param name="sb">The target string builder.</param>
    /// <param name="records">The captured records.</param>
    /// <param name="start">The index of the first record to append.</param>
    /// <param name="verbosity">How much detail to render per record.</param>
    /// <param name="withTimestamps">Whether each record's line starts with its timestamp.</param>
    /// <param name="notes">Lines to add under a record (indented like its details), or <see langword="null"/>.</param>
    internal static void AppendRecords(
        StringBuilder sb,
        IReadOnlyList<FakeLogRecord> records,
        int start,
        DumpVerbosity verbosity,
        bool withTimestamps,
        Func<FakeLogRecord, IEnumerable<string>>? notes = null)
    {
        if (records.Count <= start)
        {
            sb.AppendLine("  (no records)");
            return;
        }

        for (var i = start; i < records.Count; i++)
        {
            AppendRecord(sb, records[i], verbosity, withTimestamps);
            foreach (var note in notes?.Invoke(records[i]) ?? [])
                sb.Append("    ").AppendLine(note);
        }
    }

    /// <summary>Appends one record: its headline, then, unless <paramref name="verbosity"/> is
    /// <see cref="DumpVerbosity.Compact"/>, its properties and scopes (not at
    /// <see cref="DumpVerbosity.CompactWithException"/>) and its exception.</summary>
    /// <param name="sb">The target string builder.</param>
    /// <param name="record">The record.</param>
    /// <param name="verbosity">How much detail to render.</param>
    /// <param name="withTimestamp">Whether the headline starts with the record's timestamp.</param>
    private static void AppendRecord(StringBuilder sb, FakeLogRecord record, DumpVerbosity verbosity, bool withTimestamp)
    {
        sb.Append("  ");
        if (withTimestamp)
        {
            sb.Append(record.Timestamp.UtcDateTime.ToString("HH:mm:ss.fff", CultureInfo.InvariantCulture)).Append(' ');
        }

        sb.Append('[').Append(LevelAbbreviation(record.Level)).Append("] ");
        if (!string.IsNullOrEmpty(record.Category))
            sb.Append(SingleLine(record.Category)).Append(": ");
        sb.Append(SingleLine(Cap(record.Message))).AppendLine();

        if (verbosity is DumpVerbosity.Compact)
            return;

        if (verbosity is not DumpVerbosity.CompactWithException)
        {
            AppendStructuredState(sb, record);
            AppendScopes(sb, record);
        }

        if (record.Exception is not null)
            AppendException(sb, record.Exception, verbosity);
    }

    /// <summary>Replaces each line break (CR, LF, CRLF, and the other Unicode line separators) in a text with one space, so a message stays on one line.</summary>
    /// <param name="text">The text.</param>
    /// <returns>The text on one line.</returns>
    internal static string SingleLine(string text) => text.ReplaceLineEndings(" ");

    /// <summary>Escapes a caller-supplied string as the inside of a C# string literal reads: a backslash and a double
    /// quote become <c>\\</c> and <c>\"</c>, and each line break that <see cref="SingleLine"/> recognizes becomes its
    /// C# escape: <c>\r</c>, <c>\n</c>, <c>\f</c>, <c>\u0085</c>, <c>\u2028</c> and <c>\u2029</c>. So the text of an expression such
    /// as <c>.Containing("a\nb", ...)</c> stays on one line and shows the exact argument.</summary>
    /// <param name="text">The text.</param>
    /// <returns>The escaped text.</returns>
    internal static string EscapeLiteral(string text)
        => EscapeLineBreaks(text.Replace("\\", "\\\\", StringComparison.Ordinal).Replace("\"", "\\\"", StringComparison.Ordinal));

    /// <summary>Writes each line break that <see cref="SingleLine"/> recognizes as its C# escape (<c>\r</c>, <c>\n</c>,
    /// <c>\f</c>, <c>\u0085</c>, <c>\u2028</c>, <c>\u2029</c>) and leaves the rest of the text as it is: for a value the
    /// expression text shows outside quotes, such as a definition (<c>.Matching(Shipped#1 "Order {OrderId}")</c>), whose
    /// quotes are its own.</summary>
    /// <param name="text">The text.</param>
    /// <returns>The text on one line.</returns>
    internal static string EscapeLineBreaks(string text)
        => text.Replace("\r", "\\r", StringComparison.Ordinal)
            .Replace("\n", "\\n", StringComparison.Ordinal)
            .Replace("\f", "\\f", StringComparison.Ordinal)
            .Replace("\u0085", "\\u0085", StringComparison.Ordinal)
            .Replace("\u2028", "\\u2028", StringComparison.Ordinal)
            .Replace("\u2029", "\\u2029", StringComparison.Ordinal);

    /// <summary>The description of a filter on one line, for the expectation lines and failure messages: a filter
    /// description carries caller-supplied text (a substring, a key, a template), which may hold a line break.</summary>
    /// <param name="filter">The filter.</param>
    /// <returns>The filter's description with each line break replaced by one space.</returns>
    internal static string Describe(ILogRecordFilter filter) => SingleLine(filter.Description);

    /// <summary>Appends the exception line (its message on one line) and, at <see cref="DumpVerbosity.Verbose"/>, the full exception text.</summary>
    /// <param name="sb">The target string builder.</param>
    /// <param name="exception">The record's exception.</param>
    /// <param name="verbosity">How much detail to render.</param>
    private static void AppendException(StringBuilder sb, Exception exception, DumpVerbosity verbosity)
    {
        sb.Append("    exception: ")
            .Append(exception.GetType().Name)
            .Append(": ")
            .Append(SingleLine(Cap(exception.Message)))
            .AppendLine();

        if (verbosity is not DumpVerbosity.Verbose)
            return;

        // Full ToString() carries the stack trace and inner-exception chain. Indented
        // by 6 spaces so it visually nests under the "exception:" line and survives
        // log-aggregator rendering.
        foreach (var line in exception.ToString().Split('\n'))
        {
            sb.Append("      ").Append(line.TrimEnd('\r')).AppendLine();
        }
    }

    /// <summary>
    /// 4-character abbreviation of a log level, matching the conventional
    /// Microsoft.Extensions.Logging console formatter (<c>trce</c>, <c>dbug</c>, <c>info</c>,
    /// <c>warn</c>, <c>fail</c>, <c>crit</c>, <c>none</c>). Anything outside the standard
    /// range falls back to the level's invariant <c>ToString()</c>.
    /// </summary>
    /// <param name="level">The log level to abbreviate.</param>
    /// <returns>The 4-character abbreviation, or the level's <c>ToString()</c> for a level outside the standard
    /// range.</returns>
    public static string LevelAbbreviation(LogLevel level) => level switch
    {
        LogLevel.Trace => "trce",
        LogLevel.Debug => "dbug",
        LogLevel.Information => "info",
        LogLevel.Warning => "warn",
        LogLevel.Error => "fail",
        LogLevel.Critical => "crit",
        LogLevel.None => "none",
        _ => level.ToString(),
    };

    private static void AppendStructuredState(StringBuilder sb, FakeLogRecord record)
    {
        // FakeLogRecord.StructuredState throws when State is not a key-value-pair list
        // (e.g. ILogger.Log<TState> with custom typed state). Defensive cast on State
        // directly avoids the throwing getter.
        if (record.State is not IReadOnlyList<KeyValuePair<string, string?>> kvps || kvps.Count is 0)
            return;

        var first = true;
        foreach (var kvp in kvps)
        {
            if (string.Equals(kvp.Key, OriginalFormatKey, StringComparison.Ordinal))
                continue;

            sb.Append(first ? "    props: " : ", ").Append(PropertyText(kvp.Key, kvp.Value));
            first = false;
        }

        if (!first)
            sb.AppendLine();
    }

    /// <summary>Writes one structured property as <c>Key=value</c> on one line, each part capped, a missing key or value as
    /// the word null.</summary>
    /// <param name="key">The key, possibly missing in a pair list a caller built.</param>
    /// <param name="value">The formatted value.</param>
    /// <returns>The text.</returns>
    private static string PropertyText(string? key, string? value)
        => SingleLine(Cap(key ?? "null")) + "=" + SingleLine(Cap(value ?? "null"));

    private static void AppendScopes(StringBuilder sb, FakeLogRecord record)
    {
        if (record.Scopes.Count is 0)
            return;

        var first = true;
        foreach (var scope in record.Scopes)
        {
            sb.Append(first ? "    scope: " : " | ");
            AppendScope(sb, scope);
            first = false;
        }

        if (!first)
            sb.AppendLine();
    }

    /// <summary>Appends one scope as <see cref="LogFilter.ContainingAnywhere"/> reads it (see <see cref="ValueShapes"/>):
    /// the pairs of a key/value scope as <c>Key=value</c>, a collection as <c>[a, b]</c>, a tuple as <c>(a, b)</c>, a
    /// nested key/value value as <c>{Key=value}</c>, an empty key/value scope as <c>{}</c>, and anything else as its
    /// invariant-culture text. The own text of a scope with pairs (the literal text of a template scope, say), which the
    /// search also reads, is not written, so a hit the search names <c>scope</c> can be in text this line leaves
    /// out.</summary>
    /// <param name="sb">The target string builder.</param>
    /// <param name="scope">The scope.</param>
    private static void AppendScope(StringBuilder sb, object? scope)
        => sb.Append(scope is null ? "null" : SingleLine(ReadableText(scope)));

    /// <summary>Returns the text of one scope, or its type and what reading it threw: a scope can run code of the test's
    /// own (an enumerator, a <see cref="object.ToString"/>), and an exception from it must not take the place of the
    /// failure that is being written.</summary>
    /// <param name="scope">The scope.</param>
    /// <returns>The text, possibly on more than one line.</returns>
    private static string ReadableText(object scope)
    {
        try
        {
            return ScopeText(scope);
        }
        catch (Exception exception) when (exception is not OutOfMemoryException)
        {
            return FakeLogRecordScopeExtensions.TypeName(scope.GetType()) + " (not readable: " + exception.GetType().Name + ")";
        }
    }

    /// <summary>Returns the text of one scope for <see cref="AppendScope"/>: its pairs, its items, or its own text.</summary>
    /// <param name="scope">The scope.</param>
    /// <returns>The text, possibly on more than one line.</returns>
    private static string ScopeText(object scope)
    {
        HashSet<object> path = new(ReferenceEqualityComparer.Instance);
        var pairs = ValueShapes.Pairs(scope, ScopeItemLimit, scope: true);
        if (pairs is null)
            return ValueShapes.HasElements(scope) ? ValueText(scope, depth: 0, path) : Cap(Display(scope));

        return pairs.Taken.Count > 0
            ? JoinItems(pairs.Taken.Select(pair => Cap(pair.Key) + "=" + ValueText(pair.Value, depth: 0, path)), pairs.More)
            : EmptyPairsText(scope, pairs.More);
    }

    /// <summary>Returns the text of a key/value scope without pairs: <c>{}</c> when it is empty, <c>... (more)</c> when it
    /// is not materialized and none of its pairs came, and its own text when it has one (a template scope without
    /// placeholders, say).</summary>
    /// <param name="scope">The scope.</param>
    /// <param name="more">How many pairs were not read, or <see langword="null"/> when that is unknown.</param>
    /// <returns>The text.</returns>
    private static string EmptyPairsText(object scope, int? more)
    {
        if (ValueShapes.OwnText(scope) is not null)
            return Cap(Display(scope));

        return more is null ? "... (more)" : "{}";
    }

    /// <summary>Writes a value of a scope: a text as it is, a missing value as the word null, a key/value shape as
    /// <c>{Key=value}</c>, a tuple as <c>(a, b)</c>, a materialized collection as <c>[a, b]</c> (at most
    /// <see cref="ScopeItemLimit"/> elements, then <c>... (N more)</c>; up to <see cref="ValueShapes.MaxDepth"/> levels,
    /// then <c>...</c>; a collection that contains itself as <c>...</c>), and anything else, also an enumerable that is not
    /// materialized or that changed while it was read, as its invariant-culture text.</summary>
    /// <param name="value">The value.</param>
    /// <param name="depth">How many collections the value is inside.</param>
    /// <param name="path">The collections on the path being written.</param>
    /// <returns>The text.</returns>
    private static string ValueText(object? value, int depth, HashSet<object> path)
    {
        switch (value)
        {
            case null:
                return "null";
            case string text:
                return Cap(text);
        }

        if (!ValueShapes.HasElements(value))
            return Cap(Display(value));

        if (depth >= ValueShapes.MaxDepth || !path.Add(value))
            return "...";

        string inner;
        if (ValueShapes.Pairs(value, ScopeItemLimit) is { } pairs)
            inner = "{" + JoinItems(pairs.Taken.Select(pair => Cap(pair.Key) + "=" + ValueText(pair.Value, depth + 1, path)), pairs.More) + "}";
        else if (ValueShapes.Items(value, ScopeItemLimit) is { } items)
            inner = Wrap(value, JoinItems(items.Taken.Select(item => ValueText(item, depth + 1, path)), items.More));
        else
            inner = Cap(Display(value));
        path.Remove(value);
        return inner;
    }

    /// <summary>Returns <paramref name="text"/>, or its first <see cref="TextLimit"/> characters and how many more it has,
    /// so one long text (a serialized payload in a scope, say) cannot make a failure message megabytes long.</summary>
    /// <param name="text">The text.</param>
    /// <returns>The text, capped.</returns>
    internal static string Cap(string text)
    {
        if (text.Length <= TextLimit)
            return text;

        // A character of two UTF-16 units (an emoji, say) that straddles the limit is left out whole.
        var kept = char.IsHighSurrogate(text[TextLimit - 1]) ? TextLimit - 1 : TextLimit;
        var more = text.Length - kept;
        return string.Concat(
            text.AsSpan(0, kept), "... (", more.ToString(CultureInfo.InvariantCulture), more is 1 ? " more character)" : " more characters)");
    }

    /// <summary>Joins written elements with <c>, </c>, and notes the ones not written.</summary>
    /// <param name="written">The written elements.</param>
    /// <param name="more">How many elements were not written, or <see langword="null"/> when some were not and their number
    /// is unknown.</param>
    /// <returns>The text.</returns>
    private static string JoinItems(IEnumerable<string> written, int? more) => more switch
    {
        null => string.Join(", ", written.Append("... (more)")),
        > 0 => string.Join(", ", written.Append("... (" + more.Value.ToString(CultureInfo.InvariantCulture) + " more)")),
        _ => string.Join(", ", written),
    };

    /// <summary>Puts the items of a tuple in parentheses and those of a collection in brackets.</summary>
    /// <param name="value">The tuple or collection.</param>
    /// <param name="items">Its items, written.</param>
    /// <returns>The text.</returns>
    private static string Wrap(object value, string items) => value is ITuple ? "(" + items + ")" : "[" + items + "]";

    /// <summary>The text of a value: an <see cref="IFormattable"/> one with the invariant culture and no format, as a
    /// record stores a property, so a dump reads the same on every machine; any other as
    /// <see cref="StringBuilder.Append(object?)"/> writes it (its <c>ToString()</c>). Either is empty for a
    /// <see langword="null"/> result.</summary>
    /// <param name="value">The value.</param>
    /// <returns>The text.</returns>
    internal static string Display(object value)
        => value is IFormattable formattable
            ? formattable.ToString(format: null, CultureInfo.InvariantCulture) ?? string.Empty
            : new StringBuilder().Append(value).ToString();
}
