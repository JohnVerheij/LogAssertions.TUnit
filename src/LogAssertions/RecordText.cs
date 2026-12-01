using System;
using System.Collections.Generic;
using System.Globalization;
using System.Linq;
using Microsoft.Extensions.Logging.Testing;

namespace LogAssertions;

/// <summary>
/// Searches every text a record carries: its formatted message, its structured property values, its scopes, and the
/// messages of its exceptions. The search behind <see cref="LogFilter.ContainingAnywhere"/>, which can also name where it
/// found the substring. Scopes and values are read as <see cref="ValueShapes"/> reads them.
/// </summary>
internal sealed class RecordText
{
    /// <summary>The substring to look for.</summary>
    private readonly string _substring;

    /// <summary>The string comparison.</summary>
    private readonly StringComparison _comparison;

    /// <summary>The most locations <see cref="Locate"/> names; it says how many more there are.</summary>
    private const int LocationLimit = LogAssertionRendering.ScopeItemLimit;

    /// <summary>Where the substring was found, the first <see cref="LocationLimit"/> places, or <see langword="null"/> when
    /// the search stops at the first hit.</summary>
    private readonly List<string>? _locations;

    /// <summary>Every distinct place where the substring was found, also those past <see cref="LocationLimit"/>.</summary>
    private readonly HashSet<string> _noted = new(StringComparer.Ordinal);

    /// <summary>The collections on the path being searched, so a collection that contains itself ends that path; the same
    /// collection under another key is searched again.</summary>
    private readonly HashSet<object> _path = new(ReferenceEqualityComparer.Instance);

    /// <summary>The number of hits so far.</summary>
    private int _hits;

    /// <summary>The first scope that is not materialized and did not end within <see cref="ValueShapes.LazyPairLimit"/>
    /// pairs, or <see langword="null"/>: the rest of it is not read.</summary>
    private object? _unended;

    /// <summary>Initializes one search.</summary>
    /// <param name="substring">The substring to look for.</param>
    /// <param name="comparison">The string comparison.</param>
    /// <param name="locations">Receives where the substring was found, or <see langword="null"/> to stop at the first
    /// hit.</param>
    private RecordText(string substring, StringComparison comparison, List<string>? locations)
    {
        _substring = substring;
        _comparison = comparison;
        _locations = locations;
    }

    /// <summary>Whether the search can stop: it found the substring and does not collect locations.</summary>
    private bool Done => _hits > 0 && _locations is null;

    /// <summary>Returns <see langword="true"/> when <paramref name="substring"/> occurs anywhere in
    /// <paramref name="record"/> (see <see cref="LogFilter.ContainingAnywhere"/> for what is searched).</summary>
    /// <param name="record">The record.</param>
    /// <param name="substring">The substring to look for.</param>
    /// <param name="comparison">The string comparison.</param>
    /// <returns><see langword="true"/> when the substring occurs anywhere in the record.</returns>
    /// <exception cref="InvalidOperationException">The substring was not found, and a scope that is not materialized did
    /// not end within <see cref="ValueShapes.LazyPairLimit"/> pairs, so the rest of it could hold it.</exception>
    internal static bool Contains(FakeLogRecord record, string substring, StringComparison comparison)
    {
        var search = new RecordText(substring, comparison, locations: null);
        if (search.Search(record))
            return true;

        if (search._unended is { } scope)
        {
            var shown = LogAssertionRendering.SingleLine(LogAssertionRendering.Cap(substring));
            throw ValueShapes.Unending("ContainingAnywhere found no \"" + shown + "\" in", scope, "it cannot tell whether the rest holds it");
        }

        return false;
    }

    /// <summary>Returns where <paramref name="substring"/> occurs in <paramref name="record"/>: <c>message</c>,
    /// <c>property Key</c>, <c>scope value Key</c>, <c>scope item</c>, <c>scope</c>, <c>exception Type</c>, or
    /// <c>exception Type (inner, depth N)</c>, each once, in the order of the search: the first
    /// <see cref="LocationLimit"/>, then <c>... (N more)</c>, and a note when a scope that is not materialized did not
    /// end within <see cref="ValueShapes.LazyPairLimit"/> pairs, whose rest was not read.</summary>
    /// <param name="record">The record.</param>
    /// <param name="substring">The substring to look for.</param>
    /// <param name="comparison">The string comparison.</param>
    /// <returns>The locations; empty when the substring does not occur where it was searched.</returns>
    internal static IReadOnlyList<string> Locate(FakeLogRecord record, string substring, StringComparison comparison)
    {
        List<string> locations = [];
        var search = new RecordText(substring, comparison, locations);
        _ = search.Search(record);
        var more = search._noted.Count - locations.Count;
        if (more > 0)
            locations.Add("... (" + more.ToString(CultureInfo.InvariantCulture) + " more)");
        if (locations.Count > 0 && search._unended is not null)
            locations.Add("... (a scope that is not materialized was read up to " + ValueShapes.LazyPairLimit.ToString("N0", CultureInfo.InvariantCulture) + " pairs)");
        return locations;
    }

    /// <summary>Searches the message, the properties, the scopes, and the exceptions of <paramref name="record"/>.</summary>
    /// <param name="record">The record.</param>
    /// <returns><see langword="true"/> when the substring was found.</returns>
    private bool Search(FakeLogRecord record)
    {
        Check(record.Message, "message", name: null);
        SearchProperties(record);
        SearchScopes(record);
        if (!Done && record.Exception is { } exception)
            SearchException(exception, depth: 0);
        return _hits > 0;
    }

    /// <summary>Searches each structured property value of <paramref name="record"/>, the template excluded.</summary>
    /// <param name="record">The record.</param>
    private void SearchProperties(FakeLogRecord record)
    {
        if (Done || RecordState.Pairs(record) is not { } pairs)
            return;

        foreach (var pair in pairs.Where(static pair => !string.Equals(pair.Key, LogAssertionRendering.OriginalFormatKey, StringComparison.Ordinal)))
            Check(pair.Value, "property", pair.Key ?? "null");
    }

    /// <summary>Searches each scope of <paramref name="record"/>.</summary>
    /// <param name="record">The record.</param>
    private void SearchScopes(FakeLogRecord record)
    {
        foreach (var scope in record.Scopes)
        {
            if (Done)
                return;

            if (scope is not null)
                SearchScope(scope);
        }
    }

    /// <summary>Searches one scope: the values of a key/value scope or the items of any other collection, then, when they
    /// hold no hit, the scope's own text.</summary>
    /// <param name="scope">The scope.</param>
    private void SearchScope(object scope)
    {
        var hitsBefore = _hits;
        if (scope is not string)
            SearchScopeContents(scope);

        if (_hits == hitsBefore && ValueShapes.OwnText(scope) is { } text)
            Check(text, "scope", name: null);
    }

    /// <summary>Searches the values of a key/value scope, or the items of any other collection or tuple scope.</summary>
    /// <param name="scope">The scope, not a text.</param>
    private void SearchScopeContents(object scope)
    {
        if (ValueShapes.PairSequence(scope, scope: true) is { } pairs)
            SearchScopePairs(scope, pairs, materialized: ValueShapes.HasElements(scope));
        else if (ValueShapes.Items(scope) is { } items && _path.Add(scope))
        {
            foreach (var item in items.Taken.TakeWhile(_ => !Done))
                SearchValue(item, "scope item", name: null, depth: 1);
            _path.Remove(scope);
        }
    }

    /// <summary>Searches the values of a scope's pairs, reading one pair at a time, so a long or endless sequence of pairs
    /// is never held in memory. The reading stops at the first hit; when every location is noted, it goes on through a
    /// materialized scope, but stops a scope that is not materialized (it could be endless) at its own first hit, or
    /// where <see cref="ValueShapes.BoundedPairs"/> ends it, after <see cref="ValueShapes.LazyPairLimit"/> pairs of the
    /// source, noted as unended. A reading that throws <see cref="InvalidOperationException"/>, as a collection changed
    /// while it is read does, ends there; hits before it count.</summary>
    /// <param name="scope">The scope.</param>
    /// <param name="pairs">The pairs, as <see cref="ValueShapes.PairSequence"/> reads them.</param>
    /// <param name="materialized">Whether the scope is a materialized collection.</param>
    private void SearchScopePairs(object scope, IEnumerable<KeyValuePair<string, object?>> pairs, bool materialized)
    {
        var hitsBefore = _hits;
        using var reader = pairs.GetEnumerator();
        while (!Done && (materialized || _hits == hitsBefore) && TryMoveNext(reader))
            SearchValue(reader.Current.Value, "scope value", reader.Current.Key, depth: 0);

        if (pairs is ValueShapes.BoundedPairs { Unended: true })
            _unended ??= scope;
    }

    /// <summary>Moves <paramref name="reader"/> to the next element; <see langword="false"/> at the end, or when the
    /// enumeration throws <see cref="InvalidOperationException"/>.</summary>
    /// <typeparam name="T">The element type.</typeparam>
    /// <param name="reader">The enumerator.</param>
    /// <returns><see langword="true"/> when there is a next element.</returns>
    private static bool TryMoveNext<T>(IEnumerator<T> reader)
    {
        try
        {
            return reader.MoveNext();
        }
        catch (InvalidOperationException)
        {
            return false;
        }
    }

    /// <summary>Searches one value: a text as it is; the values of a key/value shape or the items of a collection (up to
    /// <see cref="ValueShapes.MaxDepth"/> levels, a collection that contains itself once per path); and the value's own
    /// invariant-culture text unless that is only its type name.</summary>
    /// <param name="value">The value.</param>
    /// <param name="kind">What the value is, for its location.</param>
    /// <param name="name">The key of the value, or <see langword="null"/>.</param>
    /// <param name="depth">How many collections the value is inside.</param>
    private void SearchValue(object? value, string kind, string? name, int depth)
    {
        switch (value)
        {
            case null:
                return;
            case string text:
                Check(text, kind, name);
                return;
        }

        if (depth < ValueShapes.MaxDepth && Nested(value) is { } nested && _path.Add(value))
        {
            foreach (var item in nested.TakeWhile(_ => !Done))
                SearchValue(item, kind, name, depth + 1);
            _path.Remove(value);
        }

        if (ValueShapes.OwnText(value) is { } own)
            Check(own, kind, name);
    }

    /// <summary>Searches the message of <paramref name="exception"/>, then the exceptions it wraps.</summary>
    /// <param name="exception">The exception.</param>
    /// <param name="depth">How many exceptions wrap it.</param>
    private void SearchException(Exception exception, int depth)
    {
        var type = exception.GetType().Name;
        Check(exception.Message, "exception", depth is 0 ? type : type + " (inner, depth " + depth.ToString(CultureInfo.InvariantCulture) + ")");
        IEnumerable<Exception> wrapped = exception switch
        {
            AggregateException aggregate => aggregate.InnerExceptions,
            { InnerException: { } inner } => [inner],
            _ => [],
        };

        foreach (var inner in wrapped)
        {
            if (Done)
                return;

            SearchException(inner, depth + 1);
        }
    }

    /// <summary>Counts a hit when <paramref name="text"/> contains the substring, and notes where.</summary>
    /// <param name="text">The text, or <see langword="null"/>.</param>
    /// <param name="kind">What the text is.</param>
    /// <param name="name">The key or type that names it, or <see langword="null"/>.</param>
    private void Check(string? text, string kind, string? name)
    {
        if (Done || text is null || !text.Contains(_substring, _comparison))
            return;

        _hits++;
        if (_locations is null)
            return;

        var location = name is null ? kind : kind + " " + LogAssertionRendering.SingleLine(LogAssertionRendering.Cap(name));
        if (_noted.Add(location) && _locations.Count < LocationLimit)
            _locations.Add(location);
    }

    /// <summary>Returns what a value holds: the values of a key/value shape, or the items of a collection or tuple;
    /// <see langword="null"/> for anything else.</summary>
    /// <param name="value">The value.</param>
    /// <returns>The nested values, or <see langword="null"/>.</returns>
    private static IEnumerable<object?>? Nested(object value)
        => ValueShapes.Pairs(value, int.MaxValue)?.Taken.Select(static pair => pair.Value) ?? ValueShapes.Items(value)?.Taken;

}
