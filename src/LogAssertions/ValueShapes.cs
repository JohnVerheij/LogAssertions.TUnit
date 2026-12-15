using System;
using System.Collections;
using System.Collections.Generic;
using System.Globalization;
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
/// included, and an array of pointers, whose elements cannot be boxed). A scope itself that is an <c>IEnumerable&lt;KeyValuePair&lt;string, object?&gt;&gt;</c>, the contract of a
/// logging scope, is read as pairs also when it is not materialized. The key <c>{OriginalFormat}</c>, which names a message
/// template, is left out of every key/value shape. A collection that throws <see cref="InvalidOperationException"/> while
/// it is read (changed meanwhile, or a default <c>ImmutableArray&lt;T&gt;</c>) is read by its text too. No reflection.
/// </summary>
internal static class ValueShapes
{
    /// <summary>How deep a value is read: the items of a collection, the items of an item that is a collection, and one
    /// level more.</summary>
    internal const int MaxDepth = 3;

    /// <summary>The most pairs read from a scope that is not materialized, which can be endless, by a reader that has
    /// not decided yet: far more than a real scope carries, few enough to stop within a second. A reader that gets that
    /// far without the scope ending throws the exception of <see cref="Unending"/> instead of reading on.</summary>
    internal const int LazyPairLimit = 1_000_000;

    /// <summary>Returns the exception for a scope that is not materialized and did not end within
    /// <see cref="LazyPairLimit"/> pairs.</summary>
    /// <param name="reader">Who read the scope and what it did not find, such as <c>ContainingAnywhere found no "x"
    /// in</c>.</param>
    /// <param name="scope">The scope.</param>
    /// <param name="consequence">What the reader cannot do, such as <c>it cannot tell whether the rest holds it</c>.</param>
    /// <returns>The exception.</returns>
    internal static InvalidOperationException Unending(string reader, object scope, string consequence) => new(string.Create(
        CultureInfo.InvariantCulture,
        $"{reader} the first {LazyPairLimit:N0} pairs of a scope that is not materialized ({scope.GetType().Name}), and the scope did not end there, so {consequence}: such a scope can be endless. Log the scope as a materialized collection, such as a Dictionary<string, object?> or a list of pairs."));

    /// <summary>Returns the key/value pairs of <paramref name="value"/>, up to <paramref name="limit"/> of them, with how
    /// many there are, read as <see cref="PairSequence"/> reads them; or <see langword="null"/> when it is not a key/value
    /// shape or its enumeration failed. A materialized shape is counted in full; a scope that is not materialized (it
    /// could be endless) is read up to the first pair past the limit, its total then unknown.</summary>
    /// <param name="value">The value.</param>
    /// <param name="limit">The most pairs to return.</param>
    /// <param name="scope">Whether <paramref name="value"/> is a scope itself, not a value inside one.</param>
    /// <returns>The pairs and their total, or <see langword="null"/>.</returns>
    internal static Read<KeyValuePair<string, object?>>? Pairs(object value, int limit, bool scope = false)
        => PairSequence(value, scope) is { } pairs ? Take(pairs, limit, total: null, countAll: HasElements(value)) : null;

    /// <summary>Returns the key/value pairs of <paramref name="value"/> as a sequence that reads them one at a time, the
    /// key <c>{OriginalFormat}</c> (which names a message template) left out and a missing key read as the word null; or
    /// <see langword="null"/> when it is not a materialized key/value shape: a collection of
    /// <c>KeyValuePair&lt;string, object?&gt;</c> or <c>KeyValuePair&lt;string, string?&gt;</c> pairs, or a dictionary. A
    /// scope itself (<paramref name="scope"/>) is read as pairs whenever it is an <c>IEnumerable&lt;KeyValuePair&lt;string,
    /// object?&gt;&gt;</c>, materialized or not: that is the contract of a logging scope, which logging providers and
    /// <c>WithScopeProperty</c> enumerate too; one that is not materialized as <see cref="BoundedPairs"/>, up to
    /// <see cref="LazyPairLimit"/> pairs of its own. The source is enumerated only as the sequence is.</summary>
    /// <param name="value">The value.</param>
    /// <param name="scope">Whether <paramref name="value"/> is a scope itself, not a value inside one.</param>
    /// <returns>The pairs, or <see langword="null"/>.</returns>
    internal static IEnumerable<KeyValuePair<string, object?>>? PairSequence(object value, bool scope = false) => value switch
    {
        IReadOnlyCollection<KeyValuePair<string, object?>> objects => ObjectPairs(objects),
        IEnumerable<KeyValuePair<string, object?>> objects when scope && !HasElements(objects) => new BoundedPairs(objects),
        IEnumerable<KeyValuePair<string, object?>> objects when scope => ObjectPairs(objects),
        IReadOnlyCollection<KeyValuePair<string, string?>> strings => StringPairs(strings),
        IDictionary dictionary => Entries(dictionary),
        _ => null,
    };

    /// <summary>Returns <c>KeyValuePair&lt;string, object?&gt;</c> pairs one at a time, the template key left out and a
    /// missing key read as the word null.</summary>
    /// <param name="pairs">The pairs.</param>
    /// <returns>The pairs read.</returns>
    private static IEnumerable<KeyValuePair<string, object?>> ObjectPairs(IEnumerable<KeyValuePair<string, object?>> pairs)
        => pairs.Where(static pair => !IsTemplate(pair.Key)).Select(static pair => Keyed(pair.Key, pair.Value));

    /// <summary>Returns <c>KeyValuePair&lt;string, string?&gt;</c> pairs one at a time, the template key left out and a
    /// missing key read as the word null.</summary>
    /// <param name="pairs">The pairs.</param>
    /// <returns>The pairs read.</returns>
    private static IEnumerable<KeyValuePair<string, object?>> StringPairs(IEnumerable<KeyValuePair<string, string?>> pairs)
        => pairs.Where(static pair => !IsTemplate(pair.Key)).Select(static pair => Keyed(pair.Key, pair.Value));

    /// <summary>Returns the items of <paramref name="value"/>, up to <paramref name="limit"/> of them, with how many there
    /// are: those of a tuple, or of a materialized collection that is not a text, not a key/value shape and not an array
    /// of pointers (see <see cref="IsPointerArray"/>); <see langword="null"/> for anything else, or when reading it throws
    /// <see cref="InvalidOperationException"/>, as a collection changed while it is read does, and a default
    /// <c>ImmutableArray&lt;T&gt;</c> does already for its count.</summary>
    /// <param name="value">The value.</param>
    /// <param name="limit">The most items to return.</param>
    /// <returns>The items and their total, or <see langword="null"/>.</returns>
    internal static Read<object?>? Items(object value, int limit = int.MaxValue)
    {
        try
        {
            return value switch
            {
                ITuple tuple => TupleItems(tuple, limit),
                ICollection collection when !IsPointerArray(collection) => Take(collection.Cast<object?>(), limit, collection.Count),
                IReadOnlyCollection<object?> collection => Take(collection, limit, collection.Count),
                _ => null,
            };
        }
        catch (InvalidOperationException)
        {
            return null;
        }
    }

    /// <summary>Returns <see langword="true"/> when <paramref name="value"/> is read by its elements: a materialized
    /// key/value shape, a tuple, or a materialized collection other than an array of pointers (see
    /// <see cref="IsPointerArray"/>). Looks at the type only; nothing is enumerated.</summary>
    /// <param name="value">The value.</param>
    /// <returns><see langword="true"/> for a shape with elements.</returns>
    internal static bool HasElements(object value) => value
        is IReadOnlyCollection<KeyValuePair<string, object?>> or IReadOnlyCollection<KeyValuePair<string, string?>>
        or ITuple or ICollection or IReadOnlyCollection<object?>
        && !IsPointerArray(value);

    /// <summary>Returns <see langword="true"/> when <paramref name="value"/> is an array of pointers or of function
    /// pointers (an <c>int*[]</c>, a <c>delegate*&lt;void&gt;[]</c>), the element types that are no
    /// <see cref="object"/>: its elements cannot be boxed, so enumerating it throws <see cref="NotSupportedException"/>.
    /// Such an array has no elements here; it is read by its text, as a value that is not a collection.</summary>
    /// <param name="value">The value.</param>
    /// <returns><see langword="true"/> for an array of pointers.</returns>
    private static bool IsPointerArray(object value)
        => value is Array array && !typeof(object).IsAssignableFrom(array.GetType().GetElementType());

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
    /// while it is read does. A <see cref="BoundedPairs"/> that stopped at its limit leaves the total unknown too.</summary>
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

        return source is BoundedPairs { Unended: true } ? new Read<T>(taken, Total: null) : new Read<T>(taken, total ?? counted);
    }

    /// <summary>Returns a key/value pair whose missing key reads as the word null, as a missing value
    /// does.</summary>
    /// <param name="key">The key, possibly <see langword="null"/> in a list a caller built.</param>
    /// <param name="value">The value.</param>
    /// <returns>The pair.</returns>
    private static KeyValuePair<string, object?> Keyed(string? key, object? value) => new(key ?? "null", value);

    /// <summary>Returns the entries of a dictionary as key/value pairs, one at a time, the key in its invariant-culture
    /// text and the template key left out.</summary>
    /// <param name="dictionary">The dictionary.</param>
    /// <returns>The pairs.</returns>
    private static IEnumerable<KeyValuePair<string, object?>> Entries(IDictionary dictionary)
    {
        foreach (DictionaryEntry entry in dictionary)
        {
            var key = LogAssertionRendering.Display(entry.Key);
            if (!IsTemplate(key))
                yield return new(key, entry.Value);
        }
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

    /// <summary>The pairs of a scope that is not materialized, which can be endless, read one at a time up to
    /// <see cref="LazyPairLimit"/> pairs of the source, its template pairs included, and returned as
    /// <see cref="ObjectPairs"/> returns them. A source that goes on past the limit ends the sequence there and sets
    /// <see cref="Unended"/>, so a tail of template pairs, of which nothing is returned, cannot keep a reader
    /// waiting.</summary>
    /// <param name="source">The scope's pairs.</param>
    internal sealed class BoundedPairs(IEnumerable<KeyValuePair<string, object?>> source) : IEnumerable<KeyValuePair<string, object?>>
    {
        /// <summary>Whether the last reading stopped at the limit while the source went on.</summary>
        internal bool Unended { get; private set; }

        /// <inheritdoc/>
        public IEnumerator<KeyValuePair<string, object?>> GetEnumerator()
        {
            Unended = false;
            var read = 0;
            foreach (var pair in source)
            {
                if (read == LazyPairLimit)
                {
                    Unended = true;
                    yield break;
                }

                read++;
                if (!IsTemplate(pair.Key))
                    yield return Keyed(pair.Key, pair.Value);
            }
        }

        /// <inheritdoc/>
        IEnumerator IEnumerable.GetEnumerator() => GetEnumerator();
    }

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
