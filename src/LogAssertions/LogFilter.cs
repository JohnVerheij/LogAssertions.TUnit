using System;
using System.Collections.Generic;
using System.Globalization;
using System.Linq;
using System.Text.RegularExpressions;
using Microsoft.Extensions.Logging;
using Microsoft.Extensions.Logging.Testing;

namespace LogAssertions;

/// <summary>
/// Static factory for composable <see cref="ILogRecordFilter"/> instances. The fluent
/// chain on <c>HasLogged()</c>/<c>HasNotLogged()</c>/<c>HasLoggedSequence()</c> creates
/// filters internally; this class exposes the same primitives for users who want to
/// build reusable filter objects, share them across tests, or compose them via
/// <see cref="All(ILogRecordFilter[])"/> / <see cref="Any(ILogRecordFilter[])"/> /
/// <see cref="Not(ILogRecordFilter)"/>.
/// </summary>
/// <example>
/// <code>
/// // Reusable filter shared across many tests:
/// static readonly ILogRecordFilter CriticalDbError = LogFilter.All(
///     LogFilter.AtLevel(LogLevel.Critical),
///     LogFilter.WithException&lt;DbException&gt;());
///
/// // Use via WithFilter on the assertion chain:
/// await Assert.That(collector).HasLogged().WithFilter(CriticalDbError).AtLeast(1);
/// </code>
/// </example>
public static class LogFilter
{
    private const string OriginalFormatKey = "{OriginalFormat}";

    /// <summary>Records at exactly <paramref name="level"/>.</summary>
    /// <param name="level">The log level to match.</param>
    /// <returns>A filter accepting records whose level equals <paramref name="level"/>.</returns>
    public static ILogRecordFilter AtLevel(LogLevel level)
        => new PredicateFilter(r => r.Level == level,
            string.Format(CultureInfo.InvariantCulture, "Level = {0}", level));

    /// <summary>Records whose level is any of <paramref name="levels"/>.</summary>
    /// <param name="levels">The set of log levels to match. Must be non-null.</param>
    /// <returns>A filter accepting records whose level appears in the set.</returns>
    /// <exception cref="ArgumentNullException"><paramref name="levels"/> is <see langword="null"/>.</exception>
    public static ILogRecordFilter AtLevel(params LogLevel[] levels)
    {
        ArgumentNullException.ThrowIfNull(levels);
        LogLevel[] snapshot = [.. levels];
        var description = "Level in [" + string.Join(", ", snapshot) + "]";
        return new PredicateFilter(r => Array.IndexOf(snapshot, r.Level) >= 0, description);
    }

    /// <summary>Records whose level is greater than or equal to <paramref name="level"/>.</summary>
    /// <param name="level">The minimum log level (inclusive).</param>
    /// <returns>A filter accepting records at or above the specified level.</returns>
    public static ILogRecordFilter AtLevelOrAbove(LogLevel level)
        => new PredicateFilter(r => r.Level >= level,
            string.Format(CultureInfo.InvariantCulture, "Level >= {0}", level));

    /// <summary>Records whose level is less than or equal to <paramref name="level"/>.</summary>
    /// <param name="level">The maximum log level (inclusive).</param>
    /// <returns>A filter accepting records at or below the specified level.</returns>
    public static ILogRecordFilter AtLevelOrBelow(LogLevel level)
        => new PredicateFilter(r => r.Level <= level,
            string.Format(CultureInfo.InvariantCulture, "Level <= {0}", level));

    /// <summary>Records whose formatted message contains <paramref name="substring"/>.</summary>
    /// <param name="substring">The substring to look for. Must be non-null.</param>
    /// <param name="comparison">The string comparison.</param>
    /// <returns>A filter accepting records whose message contains the substring.</returns>
    /// <exception cref="ArgumentNullException"><paramref name="substring"/> is <see langword="null"/>.</exception>
    public static ILogRecordFilter Containing(string substring, StringComparison comparison)
    {
        ArgumentNullException.ThrowIfNull(substring);
        return new PredicateFilter(
            r => r.Message.Contains(substring, comparison),
            string.Format(CultureInfo.InvariantCulture, "Message contains \"{0}\" ({1})", substring, comparison));
    }

    /// <summary>Records whose formatted message contains every one of <paramref name="substrings"/>.</summary>
    /// <param name="comparison">The string comparison.</param>
    /// <param name="substrings">The substrings; the message must contain all of them.</param>
    /// <returns>A filter accepting records whose message contains every substring.</returns>
    /// <exception cref="ArgumentNullException"><paramref name="substrings"/> is <see langword="null"/>.</exception>
    public static ILogRecordFilter ContainingAll(StringComparison comparison, params string[] substrings)
    {
        ArgumentNullException.ThrowIfNull(substrings);
        string[] snapshot = [.. substrings];
        var description = "Message contains all [" + string.Join(", ", snapshot.Select(static s => "\"" + s + "\"")) + "] (" + comparison + ")";
        return new PredicateFilter(r => snapshot.All(s => r.Message.Contains(s, comparison)), description);
    }

    /// <summary>Records whose formatted message contains any one of <paramref name="substrings"/>.</summary>
    /// <param name="comparison">The string comparison.</param>
    /// <param name="substrings">The substrings; the message must contain at least one.</param>
    /// <returns>A filter accepting records whose message contains at least one substring.</returns>
    /// <exception cref="ArgumentNullException"><paramref name="substrings"/> is <see langword="null"/>.</exception>
    public static ILogRecordFilter ContainingAny(StringComparison comparison, params string[] substrings)
    {
        ArgumentNullException.ThrowIfNull(substrings);
        string[] snapshot = [.. substrings];
        var description = "Message contains any [" + string.Join(", ", snapshot.Select(static s => "\"" + s + "\"")) + "] (" + comparison + ")";
        return new PredicateFilter(r => snapshot.Any(s => r.Message.Contains(s, comparison)), description);
    }

    /// <summary>
    /// Records that carry <paramref name="substring"/> anywhere: in the formatted message, in a structured property value,
    /// in a scope, or in the message of an exception. <see cref="Containing"/> searches the formatted message only, so a
    /// value logged as a property the template does not use, a scope value, or the message of an inner exception
    /// escapes it. The main use is a check that a secret is in no text of a record the search reads:
    /// <c>HasNotLogged().ContainingAnywhere(secret, StringComparison.Ordinal)</c>; the remarks list what it does not
    /// read (the elements of a lazy query, a generator or a one-shot sequence that is not a scope of pairs).
    /// </summary>
    /// <param name="substring">The substring to look for. Must be non-null.</param>
    /// <param name="comparison">The string comparison.</param>
    /// <returns>A filter accepting records that carry the substring anywhere.</returns>
    /// <remarks>
    /// The search covers the formatted message; every structured property value except the message template
    /// (<c>{OriginalFormat}</c>); every scope; and the message of the record's exception and of every exception it wraps
    /// (<see cref="Exception.InnerException"/>, and each of <see cref="AggregateException.InnerExceptions"/>). A scope and
    /// each value in it are read the same way: a text as it is; a key/value shape (<c>KeyValuePair&lt;string,
    /// object?&gt;</c> or <c>KeyValuePair&lt;string, string?&gt;</c> pairs, or a non-generic <see cref="System.Collections.IDictionary"/>) by its values, the
    /// key <c>{OriginalFormat}</c> (a message template) excluded; a tuple by its items; any other collection by its items;
    /// and each, collection or not, also by its own <c>ToString()</c> with the invariant culture unless that is only its
    /// type name (a tuple's own text excepted). Collections are read three levels deep, a collection that contains itself
    /// once per path. Only materialized collections are enumerated (a non-generic
    /// <see cref="System.Collections.ICollection"/>, an <c>IReadOnlyCollection&lt;object?&gt;</c>, a tuple, a key/value
    /// collection), and a scope that is an <c>IEnumerable&lt;KeyValuePair&lt;string, object?&gt;&gt;</c>, the contract of
    /// a logging scope that logging providers enumerate too, also when it is not materialized: its pairs are read one at a
    /// time, up to the first hit, and up to 1,000,000 pairs: when the substring is found nowhere in the record and such a
    /// scope goes on past them, <see cref="ILogRecordFilter.Matches"/> throws <see cref="InvalidOperationException"/>
    /// instead of reading on, as the rest of the scope could hold the substring and the scope can be endless. Each read
    /// enumerates such a scope again, so a sequence that can be read only once is used up by the first read, and a later
    /// assertion finds no pairs in it. Any other enumerable (a lazy query, a generator, a
    /// one-shot or consuming sequence) is read by its own text, and a collection that throws
    /// <see cref="InvalidOperationException"/> while it is read (changed meanwhile, or a default
    /// <c>ImmutableArray&lt;T&gt;</c>) by its text too. A scope is read when the filter runs, as the collector holds it by
    /// reference. Keys, the category, and the event name are not searched; only an item of another shape, or a scope
    /// without pairs, read by its own text can bring a name into the search. A LogAssertions.TUnit failure names, under
    /// each listed record, where the substring was found (the first 20 places), and its scope lines show each scope as it
    /// is read.
    /// </remarks>
    /// <exception cref="ArgumentNullException"><paramref name="substring"/> is <see langword="null"/>.</exception>
    public static ILogRecordFilter ContainingAnywhere(string substring, StringComparison comparison)
    {
        ArgumentNullException.ThrowIfNull(substring);
        return new AnywhereFilter(substring, comparison);
    }

    /// <summary>Records whose formatted message matches <paramref name="pattern"/>.</summary>
    /// <param name="pattern">The regular expression. Must be non-null.</param>
    /// <returns>A filter accepting records whose message matches the regex.</returns>
    /// <exception cref="ArgumentNullException"><paramref name="pattern"/> is <see langword="null"/>.</exception>
    public static ILogRecordFilter Matching(Regex pattern)
    {
        ArgumentNullException.ThrowIfNull(pattern);
        return new PredicateFilter(r => pattern.IsMatch(r.Message),
            "Message matches /" + pattern.ToString() + "/");
    }

    /// <summary>
    /// Records produced by the given <paramref name="definition"/>: equal event ID (numeric ID
    /// plus name) and equal message template. Argument values, level, exception, category, and
    /// scopes are not compared; compose further filters for those.
    /// </summary>
    /// <param name="definition">The definition (generated, see <see cref="GenerateLogDefinitionsAttribute"/>, or captured,
    /// see <see cref="LogDefinition.Capture"/>). Must be non-null.</param>
    /// <returns>A filter accepting records carrying the definition's identity.</returns>
    /// <exception cref="ArgumentNullException"><paramref name="definition"/> is <see langword="null"/>.</exception>
    public static ILogRecordFilter Matching(LogDefinition definition)
    {
        ArgumentNullException.ThrowIfNull(definition);
        return new DefinitionFilter(definition);
    }

    /// <summary>
    /// Records produced by <em>any</em> of the given definitions: the disjunction of
    /// <see cref="Matching(LogDefinition)"/> over each. Use it when one logical event is emitted by
    /// more than one definition, for example a verbose form that attaches the exception and a terse
    /// form that folds the exception text into the message, selected at run time by a flag.
    /// </summary>
    /// <param name="definition">The first definition. Must be non-null.</param>
    /// <param name="moreDefinitions">Any further definitions. Must be non-null and contain no nulls.</param>
    /// <returns>A filter accepting records carrying the identity of any supplied definition.</returns>
    /// <remarks>
    /// There is deliberately no conjunction ("matching all") counterpart over definitions: a record
    /// carries exactly one identity, so requiring it to match two distinct definitions can never be
    /// satisfied. Compose <see cref="Matching(LogDefinition)"/> with the level, property, and
    /// exception filters instead when narrowing one definition further.
    /// </remarks>
    /// <exception cref="ArgumentNullException">A required argument is <see langword="null"/>.</exception>
    public static ILogRecordFilter MatchingAny(LogDefinition definition, params LogDefinition[] moreDefinitions)
    {
        ArgumentNullException.ThrowIfNull(definition);
        ArgumentNullException.ThrowIfNull(moreDefinitions);

        var filters = new ILogRecordFilter[moreDefinitions.Length + 1];
        filters[0] = Matching(definition);
        for (var i = 0; i < moreDefinitions.Length; i++)
        {
            filters[i + 1] = Matching(moreDefinitions[i]);
        }

        return new OrFilter(filters);
    }

    /// <summary>
    /// Records matching the given captured call exactly: the definition's identity plus every
    /// placeholder value (formatted strings, order-insensitive) plus the exception (both absent,
    /// or same runtime type and equal message). Level is not compared.
    /// </summary>
    /// <param name="capturedCall">The captured call (see <see cref="LogCall.Capture"/>, invoked with the exact argument
    /// values to assert). Must be non-null.</param>
    /// <returns>A filter accepting records that match the captured call exactly.</returns>
    /// <exception cref="ArgumentNullException"><paramref name="capturedCall"/> is <see langword="null"/>.</exception>
    public static ILogRecordFilter MatchingCall(LogCall capturedCall)
    {
        ArgumentNullException.ThrowIfNull(capturedCall);
        return new CallFilter(capturedCall);
    }

    /// <summary>Records whose formatted message satisfies <paramref name="predicate"/>.</summary>
    /// <param name="predicate">The message predicate. Must be non-null.</param>
    /// <returns>A filter accepting records whose message satisfies the predicate.</returns>
    /// <exception cref="ArgumentNullException"><paramref name="predicate"/> is <see langword="null"/>.</exception>
    public static ILogRecordFilter WithMessage(Func<string, bool> predicate)
    {
        ArgumentNullException.ThrowIfNull(predicate);
        return new PredicateFilter(r => predicate(r.Message), "Message matches predicate");
    }

    /// <summary>Records whose pre-substitution message template equals <paramref name="template"/>.</summary>
    /// <param name="template">The exact template (the value MEL stores under <c>{OriginalFormat}</c>). Must be non-null.</param>
    /// <returns>A filter accepting records with the given template.</returns>
    /// <exception cref="ArgumentNullException"><paramref name="template"/> is <see langword="null"/>.</exception>
    public static ILogRecordFilter WithMessageTemplate(string template)
    {
        ArgumentNullException.ThrowIfNull(template);
        return new PredicateFilter(
            r => string.Equals(RecordState.Value(r, OriginalFormatKey), template, StringComparison.Ordinal),
            string.Format(CultureInfo.InvariantCulture, "Template = \"{0}\"", template));
    }

    /// <summary>Records whose <see cref="FakeLogRecord.Exception"/> is assignable to <typeparamref name="TException"/>.</summary>
    /// <typeparam name="TException">The exception type.</typeparam>
    /// <returns>A filter accepting records whose exception is the specified type or a subclass.</returns>
    public static ILogRecordFilter WithException<TException>() where TException : Exception
        => new PredicateFilter(static r => r.Exception is TException,
            "Exception is " + typeof(TException).Name);

    /// <summary>Records whose <see cref="FakeLogRecord.Exception"/> is non-null (any type).</summary>
    /// <returns>A filter accepting records that carry any exception.</returns>
    public static ILogRecordFilter WithException()
        => new PredicateFilter(static r => r.Exception is not null, "Exception is non-null");

    /// <summary>Records whose <see cref="FakeLogRecord.Exception"/> satisfies <paramref name="predicate"/>.</summary>
    /// <param name="predicate">The predicate. Receives the non-null exception or returns <see langword="false"/> when the record has no exception.</param>
    /// <returns>A filter accepting records whose exception satisfies the predicate.</returns>
    /// <exception cref="ArgumentNullException"><paramref name="predicate"/> is <see langword="null"/>.</exception>
    public static ILogRecordFilter WithException(Func<Exception, bool> predicate)
    {
        ArgumentNullException.ThrowIfNull(predicate);
        return new PredicateFilter(r => r.Exception is not null && predicate(r.Exception),
            "Exception matches predicate");
    }

    /// <summary>Records whose <see cref="FakeLogRecord.Exception"/> is <see langword="null"/>.</summary>
    /// <returns>A filter accepting records that carry no exception.</returns>
    /// <remarks>The complement of <see cref="WithException()"/>. Useful when a code path logs at
    /// a warning/error level but deliberately omits the exception object (for example a transport
    /// or wire library that records a null <see cref="Exception"/> when full-exception capture is
    /// disabled): asserting the <i>absence</i> of an exception is as meaningful as asserting its
    /// type.</remarks>
    public static ILogRecordFilter WithoutException()
        => new PredicateFilter(static r => r.Exception is null, "Exception is null");

    /// <summary>Records whose exception's message contains <paramref name="substring"/> under the supplied
    /// <paramref name="comparison"/>.</summary>
    /// <param name="substring">The substring to find in the exception's message. Must be non-null.</param>
    /// <param name="comparison">The string comparison rules. Project convention: pass explicitly so culture /
    /// case behavior is never silently inherited from the runtime locale.</param>
    /// <returns>A filter accepting records whose exception message contains the substring.</returns>
    /// <exception cref="ArgumentNullException"><paramref name="substring"/> is <see langword="null"/>.</exception>
    public static ILogRecordFilter WithExceptionMessage(string substring, StringComparison comparison)
    {
        ArgumentNullException.ThrowIfNull(substring);
        return new PredicateFilter(
            r => r.Exception?.Message.Contains(substring, comparison) ?? false,
            "Exception message contains \"" + substring + "\" (" + comparison + ")");
    }

    /// <summary>Records whose <see cref="FakeLogRecord.Exception"/> wraps an
    /// <see cref="Exception.InnerException"/> assignable to <typeparamref name="TInner"/>. Walks
    /// only one level (<c>Exception.InnerException</c>); deeper nesting is not searched.</summary>
    /// <typeparam name="TInner">The inner-exception type to look for.</typeparam>
    /// <returns>A filter accepting records whose exception's first-level inner is the specified type or a subclass.</returns>
    /// <remarks>Designed for the common gRPC / RPC pattern where a transport exception (e.g.
    /// <c>RpcException</c>) wraps the underlying domain exception once. Composes with
    /// <see cref="WithException{TException}"/> via <see cref="All(ILogRecordFilter[])"/>.</remarks>
    public static ILogRecordFilter WithInnerException<TInner>() where TInner : Exception
        => new PredicateFilter(
            static r => r.Exception?.InnerException is TInner,
            "InnerException is " + typeof(TInner).Name);

    /// <summary>Records whose <see cref="Exception.InnerException"/>'s
    /// <see cref="Exception.Message"/> contains <paramref name="substring"/> under the supplied
    /// <paramref name="comparison"/>. Walks only one level.</summary>
    /// <param name="substring">The substring to find in the inner exception's message. Must be non-null.</param>
    /// <param name="comparison">The string comparison rules. Project convention: pass explicitly (no default)
    ///: every public string-matching API in this package requires the caller to pick the comparison so
    /// culture / case behavior is never silently inherited from the runtime locale.</param>
    /// <returns>A filter accepting records whose first-level inner exception's message contains the substring.</returns>
    /// <exception cref="ArgumentNullException"><paramref name="substring"/> is <see langword="null"/>.</exception>
    public static ILogRecordFilter WithInnerExceptionMessage(string substring, StringComparison comparison)
    {
        ArgumentNullException.ThrowIfNull(substring);
        return new PredicateFilter(
            r => r.Exception?.InnerException?.Message.Contains(substring, comparison) ?? false,
            "InnerException message contains \"" + substring + "\" (" + comparison + ")");
    }

    /// <summary>Records containing a structured-state entry with the specified key and value.</summary>
    /// <param name="key">The structured-state key. Must be non-null.</param>
    /// <param name="value">The expected formatted-string value (ordinal); may be <see langword="null"/>, which also
    /// matches a record that has no entry for <paramref name="key"/>.</param>
    /// <returns>A filter accepting records whose structured-state entry matches.</returns>
    /// <exception cref="ArgumentNullException"><paramref name="key"/> is <see langword="null"/>.</exception>
    public static ILogRecordFilter WithProperty(string key, string? value)
    {
        ArgumentNullException.ThrowIfNull(key);
        return new PropertyFilter(
            key,
            r => string.Equals(RecordState.Value(r, key), value, StringComparison.Ordinal),
            value is null ? key + " = null" : key + " = \"" + value + "\"");
    }

    /// <summary>Records whose structured-state value at <paramref name="key"/> satisfies <paramref name="predicate"/>.</summary>
    /// <param name="key">The structured-state key. Must be non-null.</param>
    /// <param name="predicate">A predicate over the formatted value (string-typed; FakeLogRecord stores values as strings).</param>
    /// <returns>A filter accepting records whose structured-state value satisfies the predicate.</returns>
    /// <exception cref="ArgumentNullException">A required argument is <see langword="null"/>.</exception>
    public static ILogRecordFilter WithProperty(string key, Func<string?, bool> predicate)
    {
        ArgumentNullException.ThrowIfNull(key);
        ArgumentNullException.ThrowIfNull(predicate);
        return new PropertyFilter(
            key,
            r => predicate(RecordState.Value(r, key)),
            key + " matches predicate");
    }

    /// <summary>
    /// Records whose structured-state value at <paramref name="key"/> equals <paramref name="value"/> as the record
    /// stores it: its text is the text the record stores for <paramref name="value"/>, or parses back to a
    /// <typeparamref name="T"/> equal (via <see cref="EqualityComparer{T}.Default"/>) to <paramref name="value"/> or to
    /// <paramref name="value"/> read back from that text.
    /// </summary>
    /// <typeparam name="T">The parsable value type. Must implement <see cref="IParsable{TSelf}"/>.</typeparam>
    /// <param name="key">The structured-state key. Must be non-null.</param>
    /// <param name="value">The expected typed value.</param>
    /// <returns>A filter accepting records whose structured-state value equals <paramref name="value"/> as logged.</returns>
    /// <remarks>FakeLogRecord stores structured-state values as text, written with the invariant culture and no format,
    /// so a value matches at the precision the record keeps: the text of a <see cref="DateTimeOffset"/> or
    /// <see cref="DateTime"/> has no fraction of a second (and that of a <see cref="DateTime"/> no kind), and the text of
    /// a <see cref="TimeOnly"/> no seconds. A value with milliseconds, such as one from <c>TimeProvider.GetUtcNow()</c>,
    /// therefore matches a record logged in the same second, also in another offset (the same instant, compared at the
    /// logged precision). A <see cref="DateTime"/> compares its clock reading, as the record keeps no kind. When the stored
    /// text loses part of the expected value, the
    /// failure shows it with the full value: <c>CanceledAt = 11/30/2026 14:05:06 +00:00 (logged form of
    /// 2026-11-30T14:05:06.1230000+00:00)</c>. A value that is absent never matches. The <see cref="IParsable{TSelf}"/>
    /// constraint keeps the round-trip AOT-safe (no reflection).</remarks>
    /// <exception cref="ArgumentNullException"><paramref name="key"/> is <see langword="null"/>.</exception>
    public static ILogRecordFilter WithProperty<T>(string key, T value) where T : IParsable<T>
    {
        ArgumentNullException.ThrowIfNull(key);
        var matches = LoggedValue.Matcher(value);
        return new PropertyFilter(
            key,
            r => matches(RecordState.Value(r, key)),
            key + " = " + LoggedValue.Describe(value));
    }

    /// <summary>
    /// Records whose structured-state value at <paramref name="key"/> parses to a <typeparamref name="T"/>
    /// satisfying <paramref name="predicate"/>.
    /// </summary>
    /// <typeparam name="T">The parsable value type. Must implement <see cref="IParsable{TSelf}"/>.</typeparam>
    /// <param name="key">The structured-state key. Must be non-null.</param>
    /// <param name="predicate">A predicate over the parsed typed value. Must be non-null.</param>
    /// <returns>A filter accepting records whose parsed structured-state value satisfies the predicate.</returns>
    /// <remarks>The stored string is parsed back to <typeparamref name="T"/> via
    /// <see cref="IParsable{TSelf}.TryParse(string, IFormatProvider, out TSelf)"/> using
    /// <see cref="CultureInfo.InvariantCulture"/>; a value that is absent or does not parse never matches. The predicate
    /// sees the value at the precision the record keeps: a <see cref="DateTimeOffset"/> or <see cref="DateTime"/> without
    /// a fraction of a second, a <see cref="DateTime"/> of unspecified kind, a <see cref="TimeOnly"/> without
    /// seconds.</remarks>
    /// <exception cref="ArgumentNullException">A required argument is <see langword="null"/>.</exception>
    public static ILogRecordFilter WithProperty<T>(string key, Func<T, bool> predicate) where T : IParsable<T>
    {
        ArgumentNullException.ThrowIfNull(key);
        ArgumentNullException.ThrowIfNull(predicate);
        return new PropertyFilter(
            key,
            r => TryParseStructuredState<T>(r, key, out var parsed) && predicate(parsed),
            key + " matches predicate");
    }

    /// <summary>Records whose category equals <paramref name="category"/> (ordinal).</summary>
    /// <param name="category">The full category name. Must be non-null.</param>
    /// <returns>A filter accepting records emitted by the specified category.</returns>
    /// <exception cref="ArgumentNullException"><paramref name="category"/> is <see langword="null"/>.</exception>
    public static ILogRecordFilter WithCategory(string category)
    {
        ArgumentNullException.ThrowIfNull(category);
        return new PredicateFilter(
            r => string.Equals(r.Category, category, StringComparison.Ordinal),
            "Category = \"" + category + "\"");
    }

    /// <summary>Records whose <see cref="EventId.Id"/> equals <paramref name="eventId"/>.</summary>
    /// <param name="eventId">The numeric event ID.</param>
    /// <returns>A filter accepting records with the matching event ID.</returns>
    public static ILogRecordFilter WithEventId(int eventId)
        => new PredicateFilter(r => r.Id.Id == eventId,
            string.Format(CultureInfo.InvariantCulture, "EventId = {0}", eventId));

    /// <summary>Records whose <see cref="EventId.Id"/> is any of <paramref name="eventIds"/>.</summary>
    /// <param name="eventIds">The numeric event IDs to match: at least one, duplicates allowed (they match once).</param>
    /// <returns>A filter accepting records whose event ID is in the set. Its description lists the distinct IDs in braces,
    /// as <c>EventId in {1, 2}</c>.</returns>
    /// <remarks>The set is copied, so later changes to <paramref name="eventIds"/> do not affect the filter.</remarks>
    /// <exception cref="ArgumentNullException"><paramref name="eventIds"/> is <see langword="null"/>.</exception>
    /// <exception cref="ArgumentException"><paramref name="eventIds"/> is empty: a filter that accepts no record is
    /// almost always a mistake, such as an empty list that was meant to hold the IDs.</exception>
    public static ILogRecordFilter WithEventIdIn(params int[] eventIds)
    {
        ArgumentNullException.ThrowIfNull(eventIds);
        if (eventIds.Length is 0)
        {
            throw new ArgumentException("At least one event ID is required.", nameof(eventIds));
        }

        var ids = DistinctInOrder(eventIds);
        HashSet<int> set = [.. ids];
        return new PredicateFilter(r => set.Contains(r.Id.Id),
            "EventId in {" + string.Join(", ", ids.Select(static id => id.ToString(CultureInfo.InvariantCulture))) + "}");
    }

    /// <summary>The distinct event IDs, in the order they first appear.</summary>
    /// <param name="eventIds">The event IDs.</param>
    /// <returns>The distinct IDs.</returns>
    internal static int[] DistinctInOrder(int[] eventIds) => [.. eventIds.Distinct()];

    /// <summary>Records whose <see cref="EventId.Id"/> is within the inclusive range <paramref name="min"/>..<paramref name="max"/>.</summary>
    /// <param name="min">The minimum event ID (inclusive).</param>
    /// <param name="max">The maximum event ID (inclusive). Must be greater than or equal to <paramref name="min"/>.</param>
    /// <returns>A filter accepting records with event IDs in the range.</returns>
    /// <exception cref="ArgumentOutOfRangeException"><paramref name="max"/> is less than <paramref name="min"/>.</exception>
    public static ILogRecordFilter WithEventIdInRange(int min, int max)
    {
        ArgumentOutOfRangeException.ThrowIfLessThan(max, min);
        return new PredicateFilter(r => r.Id.Id >= min && r.Id.Id <= max,
            string.Format(CultureInfo.InvariantCulture, "EventId in [{0}, {1}]", min, max));
    }

    /// <summary>Records whose <see cref="EventId.Name"/> equals <paramref name="eventName"/> (ordinal).</summary>
    /// <param name="eventName">The event name. Must be non-null.</param>
    /// <returns>A filter accepting records with the matching event name.</returns>
    /// <exception cref="ArgumentNullException"><paramref name="eventName"/> is <see langword="null"/>.</exception>
    public static ILogRecordFilter WithEventName(string eventName)
    {
        ArgumentNullException.ThrowIfNull(eventName);
        return new PredicateFilter(
            r => string.Equals(r.Id.Name, eventName, StringComparison.Ordinal),
            "EventName = \"" + eventName + "\"");
    }

    /// <summary>Records emitted while a scope of type <typeparamref name="TScope"/> was active.</summary>
    /// <typeparam name="TScope">The scope state type to match.</typeparam>
    /// <returns>A filter accepting records with an active scope of the specified type.</returns>
    public static ILogRecordFilter WithScope<TScope>()
        => new PredicateFilter(static r => r.Scopes.OfType<TScope>().Any(),
            "Scope of type " + typeof(TScope).Name + " active");

    /// <summary>Records whose active scopes contain a property with the specified key and value.</summary>
    /// <param name="key">The scope-property key. Must be non-null.</param>
    /// <param name="value">The expected scope-property value; compared via <see cref="object.Equals(object?, object?)"/>.</param>
    /// <returns>A filter accepting records with a matching scope property.</returns>
    /// <remarks>A scope of pairs that is not materialized, which can be endless, is read up to 1,000,000 pairs: when no scope
    /// of the record matches and such a scope goes on past them, <see cref="ILogRecordFilter.Matches"/> throws
    /// <see cref="InvalidOperationException"/> instead of reading on.</remarks>
    /// <exception cref="ArgumentNullException"><paramref name="key"/> is <see langword="null"/>.</exception>
    public static ILogRecordFilter WithScopeProperty(string key, object? value)
    {
        ArgumentNullException.ThrowIfNull(key);
        return new ScopePropertyFilter(
            key,
            r => ScopePropertyMatches(r, key, v => Equals(v, value)),
            string.Format(CultureInfo.InvariantCulture, "Scope {0} = {1}", key, value ?? "null"));
    }

    /// <summary>Records whose active scopes contain a property with the specified key, regardless of its value.</summary>
    /// <param name="key">The scope-property key. Must be non-null.</param>
    /// <returns>A filter accepting records that carry a scope property at <paramref name="key"/>, whatever its value.</returns>
    /// <remarks>Use this when the value is produced internally and is not known to the test (for
    /// example a caller-info scope whose <c>CallerFile</c> / <c>CallerLine</c> / <c>CallerMember</c>
    /// are captured at the production log site). The value-bearing overloads assert a value; this one
    /// asserts only that the key is present. A scope property whose value is <see langword="null"/>
    /// still counts as present.
    /// A scope of pairs that is not materialized, which can be endless, is read up to 1,000,000 pairs: when no scope
    /// of the record matches and such a scope goes on past them, <see cref="ILogRecordFilter.Matches"/> throws
    /// <see cref="InvalidOperationException"/> instead of reading on.</remarks>
    /// <exception cref="ArgumentNullException"><paramref name="key"/> is <see langword="null"/>.</exception>
    public static ILogRecordFilter WithScopeProperty(string key)
    {
        ArgumentNullException.ThrowIfNull(key);
        return new ScopePropertyFilter(
            key,
            r => ScopePropertyMatches(r, key, static _ => true),
            "Scope " + key + " present");
    }

    /// <summary>Records whose active scopes contain a property whose value satisfies <paramref name="predicate"/>.</summary>
    /// <param name="key">The scope-property key. Must be non-null.</param>
    /// <param name="predicate">A predicate over the scope-property value.</param>
    /// <returns>A filter accepting records whose scope-property value satisfies the predicate.</returns>
    /// <remarks>A scope of pairs that is not materialized, which can be endless, is read up to 1,000,000 pairs: when no scope
    /// of the record matches and such a scope goes on past them, <see cref="ILogRecordFilter.Matches"/> throws
    /// <see cref="InvalidOperationException"/> instead of reading on.</remarks>
    /// <exception cref="ArgumentNullException">A required argument is <see langword="null"/>.</exception>
    public static ILogRecordFilter WithScopeProperty(string key, Func<object?, bool> predicate)
    {
        ArgumentNullException.ThrowIfNull(key);
        ArgumentNullException.ThrowIfNull(predicate);
        return new ScopePropertyFilter(
            key,
            r => ScopePropertyMatches(r, key, predicate),
            "Scope " + key + " matches predicate");
    }

    /// <summary>
    /// Records whose active scopes contain a property at <paramref name="key"/> whose value is a
    /// <typeparamref name="T"/> equal to <paramref name="value"/> (compared via
    /// <see cref="EqualityComparer{T}.Default"/>).
    /// </summary>
    /// <typeparam name="T">The scope-property value type.</typeparam>
    /// <param name="key">The scope-property key. Must be non-null.</param>
    /// <param name="value">The expected typed value.</param>
    /// <returns>A filter accepting records with a matching typed scope property.</returns>
    /// <remarks>Scope values keep their runtime type (unlike structured-state values, which are
    /// stored as strings), so the comparison is fully typed: a scope value of a different runtime
    /// type than <typeparamref name="T"/> never matches. Use this in place of the
    /// <see cref="WithScopeProperty(string, object?)"/> object overload when the scope value is a
    /// known type (for example <see cref="Guid"/> or <see cref="int"/>) to avoid boxing-comparison
    /// boilerplate at the call site.
    /// A scope of pairs that is not materialized, which can be endless, is read up to 1,000,000 pairs: when no scope
    /// of the record matches and such a scope goes on past them, <see cref="ILogRecordFilter.Matches"/> throws
    /// <see cref="InvalidOperationException"/> instead of reading on.</remarks>
    /// <exception cref="ArgumentNullException"><paramref name="key"/> is <see langword="null"/>.</exception>
    public static ILogRecordFilter WithScopeProperty<T>(string key, T value)
    {
        ArgumentNullException.ThrowIfNull(key);
        return new ScopePropertyFilter(
            key,
            r => ScopePropertyMatches(r, key, v => v is T typed && EqualityComparer<T>.Default.Equals(typed, value)),
            string.Format(CultureInfo.InvariantCulture, "Scope {0} = {1}", key, value));
    }

    /// <summary>
    /// Records whose active scopes contain a property at <paramref name="key"/> whose value is a
    /// <typeparamref name="T"/> satisfying <paramref name="predicate"/>.
    /// </summary>
    /// <typeparam name="T">The scope-property value type.</typeparam>
    /// <param name="key">The scope-property key. Must be non-null.</param>
    /// <param name="predicate">A predicate over the typed scope value. Must be non-null.</param>
    /// <returns>A filter accepting records whose typed scope-property value satisfies the predicate.</returns>
    /// <remarks>A scope value whose runtime type is not <typeparamref name="T"/> never reaches the
    /// predicate.
    /// A scope of pairs that is not materialized, which can be endless, is read up to 1,000,000 pairs: when no scope
    /// of the record matches and such a scope goes on past them, <see cref="ILogRecordFilter.Matches"/> throws
    /// <see cref="InvalidOperationException"/> instead of reading on.</remarks>
    /// <exception cref="ArgumentNullException">A required argument is <see langword="null"/>.</exception>
    public static ILogRecordFilter WithScopeProperty<T>(string key, Func<T, bool> predicate)
    {
        ArgumentNullException.ThrowIfNull(key);
        ArgumentNullException.ThrowIfNull(predicate);
        return new ScopePropertyFilter(
            key,
            r => ScopePropertyMatches(r, key, v => v is T typed && predicate(typed)),
            "Scope " + key + " matches predicate");
    }

    /// <summary>
    /// Records whose active scopes collectively contain every key/value pair in
    /// <paramref name="required"/>. Each pair must match in <i>some</i> scope, but different
    /// pairs may match in different scopes (subset match across all active scopes).
    /// </summary>
    /// <param name="required">The required scope-property key/value pairs. Must be non-null.</param>
    /// <returns>A filter accepting records whose active scopes contain every required pair.</returns>
    /// <remarks>
    /// <para>The empty-dictionary case matches every record (vacuous truth) since every
    /// element of an empty set is satisfied. Comparison is via
    /// <see cref="object.Equals(object?, object?)"/> for values; keys are compared ordinal.</para>
    /// <para>The dictionary is snapshotted on construction; mutating the input dictionary after
    /// the filter is created does not affect the filter's behavior.</para>
    /// A scope of pairs that is not materialized, which can be endless, is read up to 1,000,000 pairs: when no scope
    /// of the record matches and such a scope goes on past them, <see cref="ILogRecordFilter.Matches"/> throws
    /// <see cref="InvalidOperationException"/> instead of reading on.
    /// </remarks>
    /// <exception cref="ArgumentNullException"><paramref name="required"/> is <see langword="null"/>.</exception>
    public static ILogRecordFilter WithScopeProperties(IReadOnlyDictionary<string, object?> required)
    {
        ArgumentNullException.ThrowIfNull(required);
        // Iterate the IReadOnlyDictionary as a key/value sequence and rebuild a Dictionary so we
        // (a) snapshot the data (post-construction mutation cannot affect the predicate) and
        // (b) accept any IReadOnlyDictionary, including consumer-side ImmutableDictionary etc.
        var snapshot = new Dictionary<string, object?>(StringComparer.Ordinal);
        foreach (var kv in required)
            snapshot[kv.Key] = kv.Value;
        var description = "All scope properties: {" + string.Join(", ",
            snapshot.Select(static kv => string.Concat(kv.Key, "=", kv.Value ?? "null"))) + "}";
        return new PredicateFilter(
            r => snapshot.All(kv => ScopePropertyMatches(r, kv.Key, v => Equals(v, kv.Value))),
            description);
    }

    /// <summary>An arbitrary predicate over the full record.</summary>
    /// <param name="predicate">The predicate. Must be non-null.</param>
    /// <returns>A filter accepting records satisfying the predicate.</returns>
    /// <exception cref="ArgumentNullException"><paramref name="predicate"/> is <see langword="null"/>.</exception>
    public static ILogRecordFilter Where(Func<FakeLogRecord, bool> predicate)
    {
        ArgumentNullException.ThrowIfNull(predicate);
        return new PredicateFilter(predicate, "Custom predicate");
    }

    /// <summary>Conjunction: records matching every one of <paramref name="filters"/>.</summary>
    /// <param name="filters">The filters to AND together. May be empty (matches every record).</param>
    /// <returns>A filter accepting records that match every child filter.</returns>
    /// <exception cref="ArgumentNullException"><paramref name="filters"/> is <see langword="null"/>.</exception>
    public static ILogRecordFilter All(params ILogRecordFilter[] filters)
    {
        ArgumentNullException.ThrowIfNull(filters);
        ILogRecordFilter[] snapshot = [.. filters];
        return new AndFilter(snapshot);
    }

    /// <summary>Disjunction: records matching any one of <paramref name="filters"/>.</summary>
    /// <param name="filters">The filters to OR together. May be empty (matches no record).</param>
    /// <returns>A filter accepting records that match at least one child filter.</returns>
    /// <exception cref="ArgumentNullException"><paramref name="filters"/> is <see langword="null"/>.</exception>
    public static ILogRecordFilter Any(params ILogRecordFilter[] filters)
    {
        ArgumentNullException.ThrowIfNull(filters);
        ILogRecordFilter[] snapshot = [.. filters];
        return new OrFilter(snapshot);
    }

    /// <summary>Logical negation: records that do not match <paramref name="filter"/>.</summary>
    /// <param name="filter">The filter to negate. Must be non-null.</param>
    /// <returns>A filter accepting records the inner filter rejects.</returns>
    /// <exception cref="ArgumentNullException"><paramref name="filter"/> is <see langword="null"/>.</exception>
    public static ILogRecordFilter Not(ILogRecordFilter filter)
    {
        ArgumentNullException.ThrowIfNull(filter);
        return new NotFilter(filter);
    }

    /// <summary>
    /// Reads the structured-state value at <paramref name="key"/> (stored as a formatted string by
    /// <see cref="FakeLogRecord"/>) and parses it back to <typeparamref name="T"/> using
    /// <see cref="CultureInfo.InvariantCulture"/>.
    /// </summary>
    /// <typeparam name="T">The parsable target type.</typeparam>
    /// <param name="record">The record to inspect.</param>
    /// <param name="key">The structured-state key.</param>
    /// <param name="parsed">The parsed value when this method returns <see langword="true"/>.</param>
    /// <returns><see langword="true"/> when the key is present and its stored string parses to <typeparamref name="T"/>.</returns>
    private static bool TryParseStructuredState<T>(
        FakeLogRecord record, string key, [System.Diagnostics.CodeAnalysis.MaybeNullWhen(false)] out T parsed)
        where T : IParsable<T>
    {
        var raw = RecordState.Value(record, key);
        if (raw is not null && T.TryParse(raw, CultureInfo.InvariantCulture, out var value))
        {
            parsed = value;
            return true;
        }

        parsed = default;
        return false;
    }

    /// <summary>
    /// Walks every active scope on <paramref name="record"/>, looking for a key-value pair whose
    /// key equals <paramref name="key"/> (ordinal) and whose value satisfies
    /// <paramref name="predicate"/>, in the <see cref="IEnumerable{T}"/>-of-<see cref="KeyValuePair{TKey, TValue}"/>
    /// shape used by dictionary scopes and <see cref="LoggerMessage.DefineScope{T1}(string)"/>.
    /// </summary>
    /// <param name="record">The record to inspect.</param>
    /// <param name="key">The scope-property key.</param>
    /// <param name="predicate">The predicate applied to the matched value.</param>
    /// <returns><see langword="true"/> when at least one active scope matched.</returns>
    /// <exception cref="InvalidOperationException">No scope matched, and a scope that is not materialized did not end
    /// within <see cref="ValueShapes.LazyPairLimit"/> pairs, so the rest of it could hold a match.</exception>
    private static bool ScopePropertyMatches(FakeLogRecord record, string key, Func<object?, bool> predicate)
    {
        object? unended = null;
        foreach (var scope in record.Scopes)
        {
            if (scope is not IEnumerable<KeyValuePair<string, object?>> pairs)
                continue;

            var matched = ScopeMatches(scope, pairs, key, predicate);
            if (matched is true)
                return true;

            if (matched is null)
                unended ??= scope;
        }

        if (unended is not null)
        {
            var shown = LogAssertionRendering.SingleLine(LogAssertionRendering.Cap(key));
            throw ValueShapes.Unending("WithScopeProperty found no matching pair with the key \"" + shown + "\" in", unended, "it cannot tell whether the rest holds one");
        }

        return false;
    }

    /// <summary>
    /// Returns whether <paramref name="pairs"/> hold an entry whose key equals <paramref name="key"/> (ordinal) and whose
    /// value satisfies <paramref name="predicate"/>. A scope that is not materialized, which can be endless, is read up
    /// to <see cref="ValueShapes.LazyPairLimit"/> pairs.
    /// </summary>
    /// <param name="scope">The scope object.</param>
    /// <param name="pairs">The scope's pairs.</param>
    /// <param name="key">The scope-property key.</param>
    /// <param name="predicate">The predicate applied to the matched value.</param>
    /// <returns><see langword="true"/> when the scope matches, <see langword="false"/> when it ended without a match, and
    /// <see langword="null"/> when it is not materialized and did not end within the limit.</returns>
    private static bool? ScopeMatches(object scope, IEnumerable<KeyValuePair<string, object?>> pairs, string key, Func<object?, bool> predicate)
    {
        var materialized = ValueShapes.HasElements(scope);
        var read = 0;
        foreach (var pair in pairs)
        {
            if (!materialized && read == ValueShapes.LazyPairLimit)
                return null;

            read++;
            if (string.Equals(pair.Key, key, StringComparison.Ordinal) && predicate(pair.Value))
                return true;
        }

        return false;
    }
}
