using System;
using System.Collections;
using System.Collections.Concurrent;
using System.Collections.Frozen;
using System.Collections.Generic;
using System.Collections.Immutable;
using System.Globalization;
using System.Linq;
using Microsoft.Extensions.Logging.Testing;

namespace LogAssertions;

/// <summary>
/// Explains when a scope carries a key in a shape <see cref="LogFilter.WithScopeProperty(string)"/> and
/// <see cref="FakeLogRecordScopeExtensions.GetScopeValue{T}"/> do not read. It states facts about those scopes alone and
/// never throws: it never reads a pair scope (one <c>WithScopeProperty</c> reads, which can be of any type, endless, or
/// readable only once), it reads only unread shapes of the types <see cref="ListedType"/> lists, it compares
/// only keys that are texts, ordinally (no key is formatted or compared by its own code), and a shape whose reading
/// throws <see cref="InvalidOperationException"/> (changed while it is read, or a default <c>ImmutableArray&lt;T&gt;</c>),
/// as the scope line of a failure guards it, is taken as not carrying the key.
/// </summary>
internal static class ScopePropertyShape
{
    /// <summary>What the exporters do with a scope, a fact (not the reason of a failure): the OTLP exporter of
    /// OpenTelemetry reads any other scope as one pair under an empty key, which it leaves out, and the JSON console
    /// formatter writes any other scope as its text.</summary>
    internal const string ExportedShape =
        "The OpenTelemetry OTLP exporter and the JSON console formatter export a scope as properties only when it is an IEnumerable<KeyValuePair<string, object?>>; the OTLP exporter leaves any other scope out, and the JSON console formatter writes it as one text value.";

    /// <summary>What to log instead.</summary>
    internal const string SuggestMaterializedObjectPairs =
        "Use Dictionary<string, object?> (or a list of KeyValuePair<string, object?> pairs) for the scope.";

    /// <summary>The generic dictionaries of the base class library, each a public type, whose reading runs library code
    /// alone: walking their storage calls no method of a key or a value. A frozen dictionary is read through its public
    /// base, <see cref="FrozenDictionary{TKey, TValue}"/>.</summary>
    private static readonly FrozenSet<Type> LibraryDictionaries = new[]
    {
        typeof(Dictionary<,>),
        typeof(SortedDictionary<,>),
        typeof(SortedList<,>),
        typeof(ConcurrentDictionary<,>),
        typeof(ImmutableDictionary<,>),
        typeof(ImmutableSortedDictionary<,>),
    }.ToFrozenSet();

    /// <summary>The generic sequences of the base class library, each a public type, whose reading runs library code
    /// alone; read by their elements, as arrays are, when their element type is one of <see cref="PairHolders"/>.</summary>
    private static readonly FrozenSet<Type> LibrarySequences = new[]
    {
        typeof(List<>),
        typeof(ImmutableArray<>),
        typeof(ImmutableList<>),
    }.ToFrozenSet();

    /// <summary>The element types that can hold a <c>KeyValuePair&lt;string, string?&gt;</c> or
    /// <c>KeyValuePair&lt;string, object?&gt;</c> pair: those two, and <see cref="object"/> and <see cref="ValueType"/>,
    /// which can hold one boxed (a <see cref="KeyValuePair{TKey, TValue}"/> implements no interface). A sequence of any
    /// other element type (a <c>byte[]</c>, a <c>List&lt;int&gt;</c>, an array of pointers) holds no such pair, so it is
    /// not read at all.</summary>
    private static readonly FrozenSet<Type> PairHolders = new[]
    {
        typeof(object),
        typeof(ValueType),
        typeof(KeyValuePair<string, string>),
        typeof(KeyValuePair<string, object>),
    }.ToFrozenSet();

    /// <summary>Returns the type names of the scopes that carry <paramref name="key"/> in a key/value shape
    /// <c>WithScopeProperty</c> does not read, each once, in scope order; or <see langword="null"/> when none does. Every
    /// entry is searched, not only those a failure shows. Each name is the one
    /// <see cref="FakeLogRecordScopeExtensions.TypeName"/> gives, with its type arguments
    /// (<c>Dictionary&lt;string, string&gt;</c>), so two generic dictionaries of different types are told apart.</summary>
    /// <param name="record">The record.</param>
    /// <param name="key">The key.</param>
    /// <returns>The scope type names, or <see langword="null"/>.</returns>
    internal static IReadOnlyList<string>? WrongShapeScopeTypeNames(FakeLogRecord record, string key)
        => new ScopeShapeCache().WrongShapeScopeTypeNames(record, key);

    /// <summary>Returns a note for <paramref name="record"/> when it carries <paramref name="key"/> in scope shapes that
    /// <c>WithScopeProperty</c> does not read, naming each, or <see langword="null"/>.</summary>
    /// <param name="record">The record.</param>
    /// <param name="key">The key.</param>
    /// <returns>The note line, or <see langword="null"/>.</returns>
    internal static string? UnreadShapeNote(FakeLogRecord record, string key) => UnreadShapeNote(record, key, new ScopeShapeCache());

    /// <summary>Returns a note for <paramref name="record"/> when it carries <paramref name="key"/> in scope shapes that
    /// <c>WithScopeProperty</c> does not read, naming each, or <see langword="null"/>; a scope that
    /// <paramref name="cache"/> has read already is not read again.</summary>
    /// <param name="record">The record.</param>
    /// <param name="key">The key.</param>
    /// <param name="cache">What the scopes of one failure hold.</param>
    /// <returns>The note line, or <see langword="null"/>.</returns>
    internal static string? UnreadShapeNote(FakeLogRecord record, string key, ScopeShapeCache cache)
        => cache.WrongShapeScopeTypeNames(record, key) is { } types ? NoteLine(key, types) : null;

    /// <summary>Returns the message for <see cref="FakeLogRecordScopeExtensions.GetScopeValue{T}"/> when no pair scope
    /// carries <paramref name="key"/> but scopes of other shapes do.</summary>
    /// <param name="key">The key, already capped for display inside quotes in the caller when needed.</param>
    /// <param name="types">The type names of those scopes; at least one.</param>
    /// <returns>The message.</returns>
    internal static string GetScopeValueWrongShapeMessage(string key, IReadOnlyList<string> types)
        => LogAssertionRendering.SingleLine(
            "No scope of the record carries the key \"" + key + "\" as a KeyValuePair<string, object?> pair: " + OfType(types)
            + (types.Count is 1 ? " carries it" : " carry it") + ", which GetScopeValue and WithScopeProperty do not read. "
            + ExportedShape + " " + SuggestMaterializedObjectPairs);

    /// <summary>Returns the type names joined as a sentence lists them: <c>A</c>, <c>A and B</c>, <c>A, B and C</c>.</summary>
    /// <param name="types">The type names; at least one.</param>
    /// <returns>The list.</returns>
    internal static string Names(IReadOnlyList<string> types)
        => types.Count is 1 ? types[0] : string.Join(", ", types.Take(types.Count - 1)) + " and " + types[^1];

    /// <summary>Returns the line a failure adds when captured records carry <paramref name="key"/> in scope shapes
    /// <c>WithScopeProperty</c> does not read: how many, per scope type; a record that carries it in more than one such
    /// scope counts once, under all their types together, so the counts add up to the total. It states where the key is,
    /// not why the assertion failed: a record may carry the key as a pair too.</summary>
    /// <param name="key">The scope-property key.</param>
    /// <param name="shapes">Each set of unread scope type names with how many records carry the key in exactly those, in
    /// the order the sets first appear among the records; at least one.</param>
    /// <returns>The line.</returns>
    internal static string UnreadShapeLine(string key, IReadOnlyList<KeyValuePair<IReadOnlyList<string>, int>> shapes)
    {
        var total = shapes.Sum(static shape => shape.Value).ToString(CultureInfo.InvariantCulture);
        var where = shapes.Count is 1
            ? OfType(shapes[0].Key) + ", which WithScopeProperty does not read;"
            : "scopes of types WithScopeProperty does not read ("
                + string.Join(", ", shapes.Select(static shape => shape.Value.ToString(CultureInfo.InvariantCulture) + " in " + Names(shape.Key))) + ");";
        var text = "WithScopeProperty key \"" + LogAssertionRendering.Cap(key) + "\": " + total + " captured record(s) carry it in " + where
            + " a record may also carry it as a pair. " + ExportedShape + " " + SuggestMaterializedObjectPairs;
        return LogAssertionRendering.SingleLine(text);
    }

    /// <summary>Returns the name of <paramref name="scope"/>'s type, its public type (see <see cref="ListedType"/>), when
    /// it is a key/value shape <c>WithScopeProperty</c> does not read, of a listed type; otherwise
    /// <see langword="null"/>. Reads nothing of the scope but its type.</summary>
    /// <param name="scope">The scope.</param>
    /// <returns>The scope type name, or <see langword="null"/>.</returns>
    internal static string? UnreadShapeName(IEnumerable scope)
        => scope is not IEnumerable<KeyValuePair<string, object?>> && ListedType(scope.GetType()) is { } listed
            ? FakeLogRecordScopeExtensions.TypeName(listed)
            : null;

    /// <summary>Returns the public type to name <paramref name="type"/> by when reading its elements runs library code
    /// alone and can find a pair, or <see langword="null"/>: a <see cref="Hashtable"/>, exactly a type of
    /// <see cref="LibraryDictionaries"/> (<see cref="Dictionary{TKey, TValue}"/>,
    /// <see cref="SortedDictionary{TKey, TValue}"/>, <see cref="SortedList{TKey, TValue}"/>,
    /// <see cref="ConcurrentDictionary{TKey, TValue}"/>, <see cref="ImmutableDictionary{TKey, TValue}"/>,
    /// <see cref="ImmutableSortedDictionary{TKey, TValue}"/>), a frozen dictionary, named by its public base
    /// <see cref="FrozenDictionary{TKey, TValue}"/> (only that library can derive from it), and an array of any rank and
    /// lower bound or exactly a type of <see cref="LibrarySequences"/> (<see cref="List{T}"/>,
    /// <see cref="ImmutableArray{T}"/>, <see cref="ImmutableList{T}"/>) whose element type is one of
    /// <see cref="PairHolders"/>. Any other type, a collection of the test's own, a subclass, a wrapper such as
    /// <c>ReadOnlyDictionary</c> (which reads the dictionary it wraps), or a type the list does not name yet, can run code
    /// of its own while it is read; it is not read.</summary>
    /// <param name="type">The scope's type.</param>
    /// <returns>The public type, or <see langword="null"/>.</returns>
    private static Type? ListedType(Type type)
    {
        if (type.IsArray)
            return PairHolders.Contains(type.GetElementType()!) ? type : null;

        if (type == typeof(Hashtable))
            return type;

        if (type.IsGenericType)
        {
            var definition = type.GetGenericTypeDefinition();
            if (LibraryDictionaries.Contains(definition))
                return type;

            if (LibrarySequences.Contains(definition))
                return PairHolders.Contains(type.GetGenericArguments()[0]) ? type : null;
        }

        for (var baseType = type.BaseType; baseType is not null; baseType = baseType.BaseType)
        {
            if (baseType.IsGenericType && baseType.GetGenericTypeDefinition() == typeof(FrozenDictionary<,>))
                return baseType;
        }

        return null;
    }

    /// <summary>Returns <see langword="true"/> when the key/value shape <paramref name="shape"/> holds a key that is the
    /// text <paramref name="key"/>: a dictionary by its keys, compared only when they are texts; any other listed type
    /// (an array, a list) by its elements that are <c>KeyValuePair&lt;string, string?&gt;</c> or
    /// <c>KeyValuePair&lt;string, object?&gt;</c> pairs, whose keys always are. No key is formatted, hashed or compared by
    /// its own code. A shape whose reading throws <see cref="InvalidOperationException"/> holds no key.</summary>
    /// <param name="shape">The scope, of a type <see cref="ListedType"/> lists.</param>
    /// <param name="key">The key.</param>
    /// <returns><see langword="true"/> when the shape holds the key.</returns>
    internal static bool HoldsTextKey(IEnumerable shape, string key)
    {
        try
        {
            return shape is IDictionary dictionary ? DictionaryHoldsTextKey(dictionary, key) : ElementsHoldTextKey(shape, key);
        }
        catch (InvalidOperationException)
        {
            return false;
        }
    }

    /// <summary>Returns <see langword="true"/> when an element of <paramref name="elements"/> is a
    /// <c>KeyValuePair&lt;string, string?&gt;</c> or <c>KeyValuePair&lt;string, object?&gt;</c> whose key is the text
    /// <paramref name="key"/>. The elements are read through the non-generic enumerator, which every listed sequence
    /// has, also an array of more than one dimension or with a lower bound other than zero (only a one-dimensional array
    /// with a lower bound of zero has the generic one). A collection of <c>KeyValuePair&lt;string, object?&gt;</c> pairs
    /// that <c>WithScopeProperty</c> reads, such as a one-dimensional <c>KeyValuePair&lt;string, object?&gt;[]</c>, is a
    /// pair scope and never reaches here; such pairs in another array, or among the elements of a wider type (an
    /// <c>object[]</c>, a <c>List&lt;object&gt;</c>), are a shape it does not read. Other elements (a number in an
    /// <c>object[]</c>) hold no key; a sequence whose element type cannot hold a pair (a jagged array, whose elements are
    /// arrays) is not listed, so never read.</summary>
    /// <param name="elements">The sequence, of a type <see cref="ListedType"/> lists.</param>
    /// <param name="key">The key.</param>
    /// <returns><see langword="true"/> when an element is a pair with the key.</returns>
    private static bool ElementsHoldTextKey(IEnumerable elements, string key)
    {
        foreach (var element in elements)
        {
            var held = element switch
            {
                KeyValuePair<string, string?> text => text.Key,
                KeyValuePair<string, object?> pair => pair.Key,
                _ => null,
            };
            if (string.Equals(held, key, StringComparison.Ordinal))
                return true;
        }

        return false;
    }

    /// <summary>Returns <see langword="true"/> when <paramref name="dictionary"/> holds a key that is the text
    /// <paramref name="key"/>; keys that are not texts are passed over, never formatted.</summary>
    /// <param name="dictionary">The dictionary.</param>
    /// <param name="key">The key.</param>
    /// <returns><see langword="true"/> when the dictionary holds the key.</returns>
    private static bool DictionaryHoldsTextKey(IDictionary dictionary, string key)
    {
        var entries = dictionary.GetEnumerator();
        while (entries.MoveNext())
        {
            if (entries.Key is string text && string.Equals(text, key, StringComparison.Ordinal))
                return true;
        }

        return false;
    }

    /// <summary>Returns <c>a scope of type A</c> for one type name, <c>scopes of type A and B</c> for more.</summary>
    /// <param name="types">The type names; at least one.</param>
    /// <returns>The phrase.</returns>
    private static string OfType(IReadOnlyList<string> types)
        => (types.Count is 1 ? "a scope of type " : "scopes of type ") + Names(types);

    /// <summary>Returns the note line under one record in a failure snapshot: <c>carried in A</c> for one unread scope
    /// type, <c>carried in scopes of type A and B</c> for more. It states where the key is, not why the assertion failed:
    /// the record may carry the key as a pair too.</summary>
    /// <param name="key">The key.</param>
    /// <param name="types">The unread scope type names; at least one.</param>
    /// <returns>The note.</returns>
    private static string NoteLine(string key, IReadOnlyList<string> types)
    {
        var shown = LogAssertionRendering.SingleLine(LogAssertionRendering.Cap(key));
        var where = types.Count is 1 ? types[0] : "scopes of type " + Names(types);
        return "scope key \"" + shown + "\" is carried in " + where + ", which WithScopeProperty does not read; it may also be carried as a pair. "
            + SuggestMaterializedObjectPairs;
    }
}
