using System;
using System.Collections.Generic;
using System.Globalization;
using System.Linq;
using Microsoft.Extensions.Logging.Testing;

namespace LogAssertions;

/// <summary>
/// Explains when a scope carries a key in a shape <see cref="LogFilter.WithScopeProperty(string)"/> and
/// <see cref="FakeLogRecordScopeExtensions.GetScopeValue{T}"/> do not read. Only facts about the scopes: no filter runs,
/// a pair scope that is not materialized is never read (it can be endless, or readable only once, perhaps already by the
/// matching), and a scope whose reading throws <see cref="InvalidOperationException"/>, as the scope line of a failure
/// reads it, leads to no claim.
/// </summary>
internal static class ScopePropertyShape
{
    /// <summary>Why scopes that are not <c>IEnumerable&lt;KeyValuePair&lt;string, object?&gt;&gt;</c> do not count.</summary>
    internal const string WhyNotCounted =
        "OpenTelemetry and the JSON console formatter export a scope as structured properties only when it is an IEnumerable<KeyValuePair<string, object?>>; any other scope is written as one text value, so a match on another shape would pass in a test while production loses the property.";

    /// <summary>What to log instead.</summary>
    internal const string SuggestMaterializedObjectPairs =
        "Use Dictionary<string, object?> (or a list of KeyValuePair<string, object?> pairs) for the scope.";

    /// <summary>Returns the type names of the scopes that carry <paramref name="key"/> as a key/value shape this stack
    /// does not match but <see cref="ValueShapes.PairSequence"/> can read, each once, in scope order; or
    /// <see langword="null"/> when none does. Every entry is searched, not only those a failure shows. Each name is
    /// written as C# writes it, with its type arguments (<c>Dictionary&lt;string, string&gt;</c>), so two generic
    /// dictionaries of different types are told apart.</summary>
    /// <param name="record">The record.</param>
    /// <param name="key">The key.</param>
    /// <returns>The scope type names, or <see langword="null"/>.</returns>
    internal static IReadOnlyList<string>? WrongShapeScopeTypeNames(FakeLogRecord record, string key)
    {
        List<string>? names = null;
        foreach (var scope in record.Scopes)
        {
            if (UnreadShapeTypeName(scope, key) is not { } name)
                continue;

            names ??= [];
            if (!names.Exists(known => string.Equals(known, name, StringComparison.Ordinal)))
                names.Add(name);
        }

        return names;
    }

    /// <summary>Returns the type name of <paramref name="scope"/> when it is a key/value shape this stack does not match
    /// but <see cref="ValueShapes.PairSequence"/> can read, and it carries <paramref name="key"/>; otherwise
    /// <see langword="null"/>.</summary>
    /// <param name="scope">The scope.</param>
    /// <param name="key">The key.</param>
    /// <returns>The scope type name, or <see langword="null"/>.</returns>
    private static string? UnreadShapeTypeName(object? scope, string key)
        => scope is not (null or IEnumerable<KeyValuePair<string, object?>>)
            && ValueShapes.PairSequence(scope, scope: true) is { } pairs
            && Holds(pairs, key) is true
                ? FakeLogRecordScopeExtensions.TypeName(scope.GetType())
                : null;

    /// <summary>Returns the type names of the scopes that carry <paramref name="key"/> in a shape
    /// <c>WithScopeProperty</c> does not read, when the record's pair scopes show they lack it: each is materialized,
    /// can be read, and has no pair with the key. Otherwise <see langword="null"/>, also when a pair scope is not
    /// materialized or cannot be read: it is not taken as lacking the key.</summary>
    /// <param name="record">The record.</param>
    /// <param name="key">The key.</param>
    /// <returns>The scope type names, or <see langword="null"/>.</returns>
    internal static IReadOnlyList<string>? UnreadShapeOnly(FakeLogRecord record, string key)
    {
        foreach (var scope in record.Scopes)
        {
            if (scope is IEnumerable<KeyValuePair<string, object?>> pairs
                && (!ValueShapes.HasElements(scope) || Holds(pairs, key) is not false))
            {
                return null;
            }
        }

        return WrongShapeScopeTypeNames(record, key);
    }

    /// <summary>Returns the type names of <see cref="UnreadShapeOnly(FakeLogRecord, string)"/> when, in addition, the
    /// record carries each of <paramref name="otherKeys"/> in some scope (as a pair or in an unread shape); otherwise
    /// <see langword="null"/>. Keys only: no value is compared.</summary>
    /// <param name="record">The record.</param>
    /// <param name="key">The key.</param>
    /// <param name="otherKeys">The other scope keys the record must carry.</param>
    /// <returns>The scope type names, or <see langword="null"/>.</returns>
    internal static IReadOnlyList<string>? UnreadShapeOnlyAlongside(FakeLogRecord record, string key, IReadOnlyList<string> otherKeys)
        => UnreadShapeOnly(record, key) is { } types && otherKeys.All(other => CarriesKey(record, other)) ? types : null;

    /// <summary>Returns a note for <paramref name="record"/> when it carries <paramref name="key"/> only in scope shapes
    /// that <c>WithScopeProperty</c> does not read, naming each, or <see langword="null"/>.</summary>
    /// <param name="record">The record.</param>
    /// <param name="key">The key.</param>
    /// <returns>The note line, or <see langword="null"/>.</returns>
    internal static string? NoteWhenWrongShapeOnly(FakeLogRecord record, string key)
        => UnreadShapeOnly(record, key) is { } types ? NoteLine(key, types) : null;

    /// <summary>Returns the message for <see cref="FakeLogRecordScopeExtensions.GetScopeValue{T}"/> when no readable pair
    /// scope carries <paramref name="key"/> but scopes of other shapes do.</summary>
    /// <param name="key">The key, already capped for display inside quotes in the caller when needed.</param>
    /// <param name="types">The type names of those scopes; at least one.</param>
    /// <returns>The message.</returns>
    internal static string GetScopeValueWrongShapeMessage(string key, IReadOnlyList<string> types)
        => LogAssertionRendering.SingleLine(
            "No scope of the record carries the key \"" + key + "\" as a KeyValuePair<string, object?> pair: " + OfType(types)
            + (types.Count is 1 ? " carries it" : " carry it") + ", which GetScopeValue and WithScopeProperty do not read. "
            + WhyNotCounted + " " + SuggestMaterializedObjectPairs);

    /// <summary>Returns the type names joined as a sentence lists them: <c>A</c>, <c>A and B</c>, <c>A, B and C</c>.</summary>
    /// <param name="types">The type names; at least one.</param>
    /// <returns>The list.</returns>
    internal static string Names(IReadOnlyList<string> types)
        => types.Count is 1 ? types[0] : string.Join(", ", types.Take(types.Count - 1)) + " and " + types[^1];

    /// <summary>Returns the line a failure adds when captured records carry <paramref name="key"/> only in scope shapes
    /// <c>WithScopeProperty</c> does not read: how many, per scope type; a record that carries it in more than one such
    /// scope counts once, under all their types together, so the counts add up to the total.</summary>
    /// <param name="key">The scope-property key.</param>
    /// <param name="shapes">Each set of unread scope type names with how many records carry the key in exactly those, in
    /// the order the sets first appear among the records; at least one.</param>
    /// <param name="otherKeys">Whether only records that carry the chain's other scope keys were counted.</param>
    /// <returns>The line.</returns>
    internal static string UnreadShapeLine(string key, IReadOnlyList<KeyValuePair<IReadOnlyList<string>, int>> shapes, bool otherKeys)
    {
        var total = shapes.Sum(static shape => shape.Value).ToString(CultureInfo.InvariantCulture);
        var where = shapes.Count is 1
            ? OfType(shapes[0].Key) + ", which WithScopeProperty does not read."
            : "scopes of types WithScopeProperty does not read ("
                + string.Join(", ", shapes.Select(static shape => shape.Value.ToString(CultureInfo.InvariantCulture) + " in " + Names(shape.Key))) + ").";
        var counted = otherKeys ? " captured record(s) that also carry the other WithScopeProperty keys asked for" : " captured record(s)";
        var text = "WithScopeProperty key \"" + LogAssertionRendering.Cap(key) + "\": " + total + counted + " carry it only in " + where
            + " " + WhyNotCounted + " " + SuggestMaterializedObjectPairs;
        return LogAssertionRendering.SingleLine(text);
    }

    /// <summary>Returns <see langword="true"/> when a scope of <paramref name="record"/> carries <paramref name="key"/>:
    /// a pair scope that holds it, or a shape <c>WithScopeProperty</c> does not read. Called only for a record whose pair
    /// scopes are all materialized and could be read.</summary>
    /// <param name="record">The record.</param>
    /// <param name="key">The key.</param>
    /// <returns><see langword="true"/> when the record carries the key in some scope.</returns>
    private static bool CarriesKey(FakeLogRecord record, string key)
    {
        foreach (var scope in record.Scopes)
        {
            if (scope is IEnumerable<KeyValuePair<string, object?>> pairs && Holds(pairs, key) is true)
                return true;
        }

        return WrongShapeScopeTypeNames(record, key) is not null;
    }

    /// <summary>Returns <c>a scope of type A</c> for one type name, <c>scopes of type A and B</c> for more.</summary>
    /// <param name="types">The type names; at least one.</param>
    /// <returns>The phrase.</returns>
    private static string OfType(IReadOnlyList<string> types)
        => (types.Count is 1 ? "a scope of type " : "scopes of type ") + Names(types);

    /// <summary>Returns whether <paramref name="pairs"/> hold a pair with <paramref name="key"/>; <see langword="null"/>
    /// when reading them throws <see cref="InvalidOperationException"/>, as a collection changed while it is read does,
    /// and a default <c>ImmutableArray&lt;T&gt;</c> does.</summary>
    /// <param name="pairs">The pairs, of a materialized shape.</param>
    /// <param name="key">The key.</param>
    /// <returns>Whether the key is there, or <see langword="null"/> when the pairs cannot be read.</returns>
    private static bool? Holds(IEnumerable<KeyValuePair<string, object?>> pairs, string key)
    {
        try
        {
            return pairs.Any(pair => string.Equals(pair.Key, key, StringComparison.Ordinal));
        }
        catch (InvalidOperationException)
        {
            return null;
        }
    }

    /// <summary>Returns the note line under one record in a failure snapshot: <c>only in A</c> for one unread scope type,
    /// <c>only in scopes of type A and B</c> for more.</summary>
    /// <param name="key">The key.</param>
    /// <param name="types">The unread scope type names; at least one.</param>
    /// <returns>The note.</returns>
    private static string NoteLine(string key, IReadOnlyList<string> types)
    {
        var shown = LogAssertionRendering.SingleLine(LogAssertionRendering.Cap(key));
        var where = types.Count is 1 ? types[0] : "scopes of type " + Names(types);
        return "scope key \"" + shown + "\" is carried only in " + where + ", which WithScopeProperty does not read. "
            + SuggestMaterializedObjectPairs;
    }
}
