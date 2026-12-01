using System;
using System.Collections;
using System.Collections.Generic;
using System.Linq;
using System.Runtime.CompilerServices;

namespace LogAssertions;

/// <summary>
/// How a scope or a value is read, the same for <see cref="LogFilter.ContainingAnywhere"/> and for the scope lines of a
/// failure or dump: a text as it is; key/value pairs (a collection of <c>KeyValuePair&lt;string, object?&gt;</c> or
/// <c>KeyValuePair&lt;string, string?&gt;</c> pairs, or any non-generic <see cref="IDictionary"/>, such as a
/// <c>Dictionary&lt;string, string[]&gt;</c>) by their values; a tuple by its items; a materialized collection (a
/// non-generic <see cref="ICollection"/>, such as an array or a <see cref="List{T}"/>, or an
/// <c>IReadOnlyCollection&lt;object?&gt;</c>, such as a <c>HashSet&lt;string&gt;</c>) by its items; and anything else,
/// also any other <see cref="IEnumerable"/> (a lazy query, a generator, a one-shot or consuming sequence), by its
/// invariant-culture text, without enumerating it (a value-typed set such as <c>HashSet&lt;int&gt;</c>, which is neither,
/// included). A scope itself that is an <c>IEnumerable&lt;KeyValuePair&lt;string, object?&gt;&gt;</c>, the contract of a
/// logging scope, is read as pairs also when it is not materialized. A collection whose enumeration throws
/// <see cref="InvalidOperationException"/> (changed while it is read) is read by its text too. No reflection.
/// </summary>
internal static class ValueShapes
{
    /// <summary>How deep a value is read: the items of a collection, the items of an item that is a collection, and one
    /// level more.</summary>
    internal const int MaxDepth = 3;

    /// <summary>Returns the key/value pairs of <paramref name="value"/> (the template key <c>{OriginalFormat}</c> of a
    /// scope created from a message template left out), up to <paramref name="limit"/> of them, with how many there are;
    /// or <see langword="null"/> when it is not a materialized key/value shape or its enumeration failed. A scope itself
    /// (<paramref name="scope"/>) is read as pairs whenever it is an <c>IEnumerable&lt;KeyValuePair&lt;string,
    /// object?&gt;&gt;</c>, materialized or not: that is the contract of a logging scope, which logging providers and
    /// <c>WithScopeProperty</c> enumerate too.</summary>
    /// <param name="value">The value.</param>
    /// <param name="limit">The most pairs to return.</param>
    /// <param name="scope">Whether <paramref name="value"/> is a scope itself, not a value inside one.</param>
    /// <returns>The pairs and their total, or <see langword="null"/>.</returns>
    internal static Read<KeyValuePair<string, object?>>? Pairs(object value, int limit = int.MaxValue, bool scope = false) => value switch
    {
        IReadOnlyCollection<KeyValuePair<string, object?>> objects => ObjectPairs(objects, limit, countAll: true),
        IEnumerable<KeyValuePair<string, object?>> objects when scope => ObjectPairs(objects, limit, countAll: false),
        _ => OtherPairs(value, limit),
    };

    /// <summary>Reads the pairs of a collection of <c>KeyValuePair&lt;string, object?&gt;</c> pairs, the template key
    /// left out and a missing key read as the word null.</summary>
    /// <param name="objects">The pairs.</param>
    /// <param name="limit">The most pairs to return.</param>
    /// <param name="countAll">Whether to count the pairs past <paramref name="limit"/>: so for a materialized collection;
    /// a sequence that is not materialized (it could be endless) stops at the first pair past the limit, its total
    /// unknown.</param>
    /// <returns>The pairs read, or <see langword="null"/> when the enumeration failed.</returns>
    private static Read<KeyValuePair<string, object?>>? ObjectPairs(IEnumerable<KeyValuePair<string, object?>> objects, int limit, bool countAll)
        => Take(objects.Where(static pair => !IsTemplate(pair.Key)).Select(static pair => Keyed(pair.Key, pair.Value)), limit, total: null, countAll);

    /// <summary>Reads the pairs of a collection of <c>KeyValuePair&lt;string, string?&gt;</c> pairs or of a dictionary;
    /// <see langword="null"/> for any other value.</summary>
    /// <param name="value">The value.</param>
    /// <param name="limit">The most pairs to return.</param>
    /// <returns>The pairs read, or <see langword="null"/>.</returns>
    private static Read<KeyValuePair<string, object?>>? OtherPairs(object value, int limit) => value switch
    {
        IReadOnlyCollection<KeyValuePair<string, string?>> strings => Take(
            strings.Select(static pair => Keyed(pair.Key, pair.Value)), limit, strings.Count),
        IDictionary dictionary => Take(Entries(dictionary), limit, dictionary.Count),
        _ => null,
    };

    /// <summary>Returns the items of <paramref name="value"/>, up to <paramref name="limit"/> of them, with how many there
    /// are: those of a tuple, or of a materialized collection that is not a text and not a key/value shape;
    /// <see langword="null"/> for anything else, or when the enumeration failed.</summary>
    /// <param name="value">The value.</param>
    /// <param name="limit">The most items to return.</param>
    /// <returns>The items and their total, or <see langword="null"/>.</returns>
    internal static Read<object?>? Items(object value, int limit = int.MaxValue) => value switch
    {
        ITuple tuple => TupleItems(tuple, limit),
        ICollection collection => Take(collection.Cast<object?>(), limit, collection.Count),
        IReadOnlyCollection<object?> collection => Take(collection, limit, collection.Count),
        _ => null,
    };

    /// <summary>Returns <see langword="true"/> when <paramref name="value"/> is read by its elements: a materialized
    /// key/value shape, a tuple, or a materialized collection. Looks at the type only; nothing is enumerated.</summary>
    /// <param name="value">The value.</param>
    /// <returns><see langword="true"/> for a shape with elements.</returns>
    internal static bool HasElements(object value) => value
        is IReadOnlyCollection<KeyValuePair<string, object?>> or IReadOnlyCollection<KeyValuePair<string, string?>>
        or ITuple or ICollection or IReadOnlyCollection<object?>;

    /// <summary>Returns the own text of <paramref name="value"/>, with the invariant culture, or <see langword="null"/>
    /// when that says nothing of its own: a text that is only its type name (a type that does not override
    /// <see cref="object.ToString"/>), or the text of a tuple, which its items give.</summary>
    /// <param name="value">The value.</param>
    /// <returns>The text, or <see langword="null"/>.</returns>
    internal static string? OwnText(object value)
    {
        if (value is ITuple)
            return null;

        var text = LogAssertionRendering.Display(value);
        return string.Equals(text, value.GetType().ToString(), StringComparison.Ordinal) ? null : text;
    }

    /// <summary>Reads up to <paramref name="limit"/> elements. With a known <paramref name="total"/> the reading stops
    /// at the limit; without one it counts every element, unless <paramref name="countAll"/> is
    /// <see langword="false"/>: then it stops at the first element past the limit and leaves the total unknown. Returns
    /// <see langword="null"/> when the enumeration throws <see cref="InvalidOperationException"/>, as a collection changed
    /// while it is read does.</summary>
    /// <typeparam name="T">The element type.</typeparam>
    /// <param name="source">The elements.</param>
    /// <param name="limit">The most elements to keep.</param>
    /// <param name="total">How many elements the collection holds, or <see langword="null"/> to count them.</param>
    /// <param name="countAll">Whether to count the elements past the limit when the total is not known.</param>
    /// <returns>The elements read, or <see langword="null"/>.</returns>
    private static Read<T>? Take<T>(IEnumerable<T> source, int limit, int? total, bool countAll = true)
    {
        List<T> taken = [];
        var counted = 0;
        try
        {
            foreach (var element in source)
            {
                if (taken.Count < limit)
                    taken.Add(element);
                else if (total is not null || !countAll)
                    return new Read<T>(taken, total);
                counted++;
            }
        }
        catch (InvalidOperationException)
        {
            return null;
        }

        return new Read<T>(taken, total ?? counted);
    }

    /// <summary>Returns a key/value pair whose missing key reads as the word null, as a missing value
    /// does.</summary>
    /// <param name="key">The key, possibly <see langword="null"/> in a list a caller built.</param>
    /// <param name="value">The value.</param>
    /// <returns>The pair.</returns>
    private static KeyValuePair<string, object?> Keyed(string? key, object? value) => new(key ?? "null", value);

    /// <summary>Returns the entries of a dictionary as key/value pairs, the key in its invariant-culture text.</summary>
    /// <param name="dictionary">The dictionary.</param>
    /// <returns>The pairs.</returns>
    private static IEnumerable<KeyValuePair<string, object?>> Entries(IDictionary dictionary)
    {
        foreach (DictionaryEntry entry in dictionary)
            yield return new(LogAssertionRendering.Display(entry.Key), entry.Value);
    }

    /// <summary>Reads up to <paramref name="limit"/> items of a tuple.</summary>
    /// <param name="tuple">The tuple.</param>
    /// <param name="limit">The most items to keep.</param>
    /// <returns>The items read.</returns>
    private static Read<object?> TupleItems(ITuple tuple, int limit)
    {
        List<object?> taken = [];
        for (var i = 0; i < Math.Min(tuple.Length, limit); i++)
            taken.Add(tuple[i]);
        return new Read<object?>(taken, tuple.Length);
    }

    /// <summary>Returns <see langword="true"/> for the key that carries a message template, not a value.</summary>
    /// <param name="key">The key.</param>
    /// <returns><see langword="true"/> for <c>{OriginalFormat}</c>.</returns>
    private static bool IsTemplate(string key) => string.Equals(key, LogAssertionRendering.OriginalFormatKey, StringComparison.Ordinal);

    /// <summary>Elements read from a collection: the first ones, and how many the collection holds.</summary>
    /// <typeparam name="T">The element type.</typeparam>
    /// <param name="Taken">The elements read, in order.</param>
    /// <param name="Total">How many elements the collection holds, or <see langword="null"/> when there are more than
    /// were read and the reading stopped without counting them.</param>
    internal sealed record Read<T>(IReadOnlyList<T> Taken, int? Total)
    {
        /// <summary>How many elements were not read, or <see langword="null"/> when some were not and their number is
        /// unknown.</summary>
        internal int? More => Total - Taken.Count;
    }
}
