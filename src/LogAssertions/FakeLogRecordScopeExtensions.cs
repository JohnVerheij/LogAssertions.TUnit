using System;
using System.Collections.Frozen;
using System.Collections.Generic;
using System.Text;
using Microsoft.Extensions.Logging.Testing;

namespace LogAssertions;

/// <summary>
/// Reads a value from the scopes of a captured record, for an assertion on the value itself, typically on the record that
/// <c>GetMatch()</c> returns: a JSON payload logged in a scope, compared as JSON by a JSON assertion, or any value that a
/// filter can only accept or refuse without saying where it differs.
/// </summary>
public static class FakeLogRecordScopeExtensions
{
    /// <summary>The most scope keys a <see cref="KeyNotFoundException"/> names.</summary>
    private const int KeyLimit = LogAssertionRendering.ScopeItemLimit;

    /// <summary>The C# keyword of each type that has one, the name <see cref="TypeName"/> gives it.</summary>
    private static readonly FrozenDictionary<Type, string> Keywords = new Dictionary<Type, string>
    {
        [typeof(bool)] = "bool",
        [typeof(byte)] = "byte",
        [typeof(sbyte)] = "sbyte",
        [typeof(char)] = "char",
        [typeof(decimal)] = "decimal",
        [typeof(double)] = "double",
        [typeof(float)] = "float",
        [typeof(int)] = "int",
        [typeof(uint)] = "uint",
        [typeof(long)] = "long",
        [typeof(ulong)] = "ulong",
        [typeof(short)] = "short",
        [typeof(ushort)] = "ushort",
        [typeof(object)] = "object",
        [typeof(string)] = "string",
    }.ToFrozenDictionary();

    /// <summary>The value tuples C# writes with parentheses, <c>(int, string)</c>: those of two to seven elements. One of
    /// one element, or of eight or more (whose last argument nests the rest), keeps its generic name.</summary>
    private static readonly FrozenSet<Type> Tuples = new[]
    {
        typeof(ValueTuple<,>),
        typeof(ValueTuple<,,>),
        typeof(ValueTuple<,,,>),
        typeof(ValueTuple<,,,,>),
        typeof(ValueTuple<,,,,,>),
        typeof(ValueTuple<,,,,,,>),
    }.ToFrozenSet();

    /// <summary>
    /// Returns the value under <paramref name="key"/> in the scopes of <paramref name="record"/>, from the innermost scope
    /// that carries the key, as <typeparamref name="T"/>.
    /// </summary>
    /// <typeparam name="T">The type of the value, such as <see cref="string"/> for a JSON payload, or
    /// <see cref="object"/> for any value.</typeparam>
    /// <param name="record">The record.</param>
    /// <param name="key">The scope-property key, compared ordinally.</param>
    /// <returns>The value, or <see langword="null"/> when the scope holds <see langword="null"/> under the key.</returns>
    /// <remarks>
    /// The scopes read are those <see cref="LogFilter.WithScopeProperty(string)"/> reads: each scope that is an
    /// <c>IEnumerable&lt;KeyValuePair&lt;string, object?&gt;&gt;</c>, such as a <c>Dictionary&lt;string, object?&gt;</c>
    /// or a scope created from a message template. Where that filter accepts any scope that carries the key, this method
    /// takes one value: the innermost scope that carries the key, begun last, gives it, and within one scope the first
    /// pair with the key. The value is the object the scope holds, not a text, as a <c>FakeLogger</c> keeps each scope by
    /// reference. A scope that is not materialized, which can be endless, is read up to 1,000,000 pairs. Unlike
    /// <c>FakeLogRecord.GetStructuredStateValue</c>, which returns <see langword="null"/> for a key the state does not
    /// carry, a missing key throws, so a typo does not read as a logged <see langword="null"/>.
    /// </remarks>
    /// <exception cref="ArgumentNullException"><paramref name="record"/> or <paramref name="key"/> is
    /// <see langword="null"/>.</exception>
    /// <exception cref="KeyNotFoundException">No scope of the record carries the key as a pair; the message names the
    /// scope of another shape that holds the key (such as a <c>Dictionary&lt;string, string&gt;</c>) and why it does not
    /// count, or else the keys the pair scopes do carry.</exception>
    /// <exception cref="InvalidCastException">The value is not a <typeparamref name="T"/>, or is <see langword="null"/>
    /// and <typeparamref name="T"/> cannot hold it.</exception>
    /// <exception cref="InvalidOperationException">A scope that is not materialized did not end within 1,000,000 pairs
    /// before a scope that carries the key was found, inner scopes first, so the rest of it could hold the key and its
    /// value would be the one to return.</exception>
    public static T? GetScopeValue<T>(this FakeLogRecord record, string key)
    {
        ArgumentNullException.ThrowIfNull(record);
        ArgumentNullException.ThrowIfNull(key);

        List<string> keys = [];
        var pairScopes = 0;
        for (var i = record.Scopes.Count - 1; i >= 0; i--)
        {
            if (record.Scopes[i] is not IEnumerable<KeyValuePair<string, object?>> pairs)
                continue;

            pairScopes++;

            var (found, value) = Find(record.Scopes[i]!, pairs, key, keys);
            if (found is true)
                return As<T>(key, value);

            if (found is null)
            {
                var shown = LogAssertionRendering.SingleLine(LogAssertionRendering.Cap(key));
                throw ValueShapes.Unending("GetScopeValue found no pair with the key \"" + shown + "\" in", record.Scopes[i]!, "it cannot tell whether the rest holds one");
            }
        }

        // Every pair scope has ended without the key (one that did not end has thrown above), so none is read again.
        if (ScopePropertyShape.WrongShapeScopeTypeNames(record, key) is { } wrongShapes)
        {
            var capped = LogAssertionRendering.SingleLine(LogAssertionRendering.Cap(key));
            throw new KeyNotFoundException(ScopePropertyShape.GetScopeValueWrongShapeMessage(capped, wrongShapes));
        }

        throw new KeyNotFoundException(Missing(key, keys, pairScopes));
    }

    /// <summary>Looks for <paramref name="key"/> in the pairs of one scope, noting the other keys it reads; a scope that
    /// is not materialized is read up to <see cref="ValueShapes.LazyPairLimit"/> pairs.</summary>
    /// <param name="scope">The scope.</param>
    /// <param name="pairs">The scope's pairs.</param>
    /// <param name="key">The key.</param>
    /// <param name="keys">Receives the distinct keys read, each capped, up to <see cref="KeyLimit"/> and one more.</param>
    /// <returns><see langword="true"/> and the value when the scope carries the key, <see langword="false"/> when it
    /// ended without it, and <see langword="null"/> when it is not materialized and did not end within the limit.</returns>
    private static (bool? Found, object? Value) Find(object scope, IEnumerable<KeyValuePair<string, object?>> pairs, string key, List<string> keys)
    {
        var materialized = ValueShapes.HasElements(scope);
        var read = 0;
        foreach (var pair in pairs)
        {
            if (!materialized && read == ValueShapes.LazyPairLimit)
                return (null, null);

            read++;
            if (string.Equals(pair.Key, key, StringComparison.Ordinal))
                return (true, pair.Value);

            if (keys.Count > KeyLimit)
                continue;

            var name = LogAssertionRendering.Cap(pair.Key ?? "null");
            if (!keys.Contains(name))
                keys.Add(name);
        }

        return (false, null);
    }

    /// <summary>Returns <paramref name="value"/> as <typeparamref name="T"/>.</summary>
    /// <typeparam name="T">The type asked for.</typeparam>
    /// <param name="key">The key, for the message.</param>
    /// <param name="value">The value.</param>
    /// <returns>The value.</returns>
    /// <exception cref="InvalidCastException">The value is not a <typeparamref name="T"/>, or is <see langword="null"/>
    /// and <typeparamref name="T"/> cannot hold it.</exception>
    private static T? As<T>(string key, object? value)
    {
        if (value is T typed)
            return typed;

        var held = value?.GetType();
        if (held is null && default(T) is null)
            return default;

        var shown = LogAssertionRendering.SingleLine(LogAssertionRendering.Cap(key));
        var asked = TypeName(typeof(T));
        throw new InvalidCastException(held is null
            ? "The scope value under \"" + shown + "\" is null, which " + asked + " cannot hold."
            : "The scope value under \"" + shown + "\" is of type " + TypeName(held) + ", not the " + asked + " asked for.");
    }

    /// <summary>Returns a name C# accepts for <paramref name="type"/>, without its namespace: its keyword where it has one
    /// (<see langword="int"/>, <see langword="string"/>, <see langword="object"/>), <c>long?</c> for a nullable value
    /// type, <c>List&lt;int&gt;</c> for a generic type, <c>(int, string)</c> for a value tuple of two to seven elements,
    /// <c>Outer&lt;int&gt;.Inner</c> for a nested type (each type argument with the type that declares it), and
    /// <c>KeyValuePair&lt;string, string&gt;[]</c> for an array (<c>[,]</c> for two dimensions, <c>int[][,]</c> for an
    /// array of <c>int[,]</c>). A type C# also names by a
    /// keyword that is not one of those keeps its .NET name, which C# accepts as well: <c>IntPtr</c> (<see langword="nint"/>). The
    /// one name C# does not accept is that of a one-dimensional array with a lower bound other than zero, a type C# cannot
    /// write, named as .NET names it: <c>KeyValuePair&lt;string, string&gt;[*]</c>. Also names the scope type of the
    /// scope-shape messages.</summary>
    /// <param name="type">The type.</param>
    /// <returns>The name.</returns>
    internal static string TypeName(Type type)
    {
        if (Keywords.TryGetValue(type, out var keyword))
            return keyword;

        if (Nullable.GetUnderlyingType(type) is { } underlying)
            return TypeName(underlying) + "?";

        if (type.IsArray)
            return ArrayName(type);

        Type[] arguments = type.IsGenericType ? type.GetGenericArguments() : [];
        return type.IsGenericType && Tuples.Contains(type.GetGenericTypeDefinition())
            ? "(" + Join(arguments, 0, arguments.Length) + ")"
            : Declared(type, arguments, arguments.Length);
    }

    /// <summary>Returns the name of <paramref name="type"/> after the names of the types that declare it, as C# writes a
    /// nested type: <c>Outer&lt;int&gt;.Inner</c>. The first <paramref name="count"/> of <paramref name="arguments"/>
    /// belong to <paramref name="type"/> and the types around it: the outer ones take the leading arguments, as many as
    /// they declare, and <paramref name="type"/> the rest.</summary>
    /// <param name="type">The type.</param>
    /// <param name="arguments">The generic arguments of the innermost type, which holds those of all.</param>
    /// <param name="count">How many of them belong to <paramref name="type"/> and the types around it.</param>
    /// <returns>The name.</returns>
    private static string Declared(Type type, Type[] arguments, int count)
    {
        var outer = string.Empty;
        var inherited = 0;
        if (type.DeclaringType is { } declaring)
        {
            inherited = declaring.GetGenericArguments().Length;
            outer = Declared(declaring, arguments, inherited) + ".";
        }

        var name = type.Name;
        var tick = name.IndexOf('`', StringComparison.Ordinal);
        var simple = tick < 0 ? name : name[..tick];
        var own = count - inherited;
        return own > 0 ? outer + simple + "<" + Join(arguments, inherited, own) + ">" : outer + simple;
    }

    /// <summary>Returns the names of <paramref name="count"/> of <paramref name="types"/> from
    /// <paramref name="start"/>, joined by commas.</summary>
    /// <param name="types">The types.</param>
    /// <param name="start">The first.</param>
    /// <param name="count">How many.</param>
    /// <returns>The names.</returns>
    private static string Join(Type[] types, int start, int count)
    {
        var names = new string[count];
        for (var i = 0; i < count; i++)
            names[i] = TypeName(types[start + i]);
        return string.Join(", ", names);
    }

    /// <summary>Returns the name of the array type <paramref name="type"/>: the element type that is not an array, then
    /// the brackets of each array from the outer to the inner one, the order C# writes them in: an array of
    /// <c>int[,]</c> is <c>int[][,]</c>.</summary>
    /// <param name="type">The array type.</param>
    /// <returns>The name.</returns>
    private static string ArrayName(Type type)
    {
        var brackets = new StringBuilder();
        var element = type;
        while (element.IsArray)
        {
            brackets.Append(ArrayBrackets(element));
            element = element.GetElementType()!;
        }

        return TypeName(element) + brackets.ToString();
    }

    /// <summary>Returns the brackets of the array type <paramref name="type"/>: <c>[]</c> for a one-dimensional array
    /// with a lower bound of zero, <c>[*]</c> for a one-dimensional array of another kind, <c>[,]</c> for two
    /// dimensions, and a comma more for each further dimension.</summary>
    /// <param name="type">The array type.</param>
    /// <returns>The brackets.</returns>
    private static string ArrayBrackets(Type type)
    {
        if (type.IsSZArray)
            return "[]";

        var rank = type.GetArrayRank();
        return rank is 1 ? "[*]" : "[" + new string(',', rank - 1) + "]";
    }

    /// <summary>Returns the message for a key that no scope carries, with the keys the scopes do carry.</summary>
    /// <param name="key">The key.</param>
    /// <param name="keys">The keys read.</param>
    /// <param name="pairScopes">How many scopes are sequences of pairs.</param>
    /// <returns>The message.</returns>
    private static string Missing(string key, List<string> keys, int pairScopes)
    {
        var shown = "\"" + LogAssertionRendering.SingleLine(LogAssertionRendering.Cap(key)) + "\"";
        if (pairScopes is 0)
            return "No scope of the record carries the key " + shown + ": no scope of it is a sequence of KeyValuePair<string, object?> pairs.";

        if (keys.Count is 0)
            return "No scope of the record carries the key " + shown + ": its scopes of KeyValuePair<string, object?> pairs are empty.";

        var listed = keys.Count > KeyLimit
            ? string.Join(", ", keys.GetRange(0, KeyLimit)) + ", ... (more)"
            : string.Join(", ", keys);
        return "No scope of the record carries the key " + shown + "; the scopes carry: " + LogAssertionRendering.SingleLine(listed) + ".";
    }
}
