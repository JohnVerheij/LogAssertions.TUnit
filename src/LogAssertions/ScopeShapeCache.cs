using System;
using System.Collections;
using System.Collections.Generic;
using Microsoft.Extensions.Logging.Testing;

namespace LogAssertions;

/// <summary>
/// What the scopes of the records of one failure hold, so that each scope instance is read at most once per key, however
/// many records share it: a large scope around many records, or many <c>WithScopeProperty</c> keys of one chain, cost one
/// read each. Scopes are told apart by reference (no method of a scope runs for it), and a cache lives as long as the
/// failure it serves: a scope that changes later is read again by the next failure.
/// </summary>
internal sealed class ScopeShapeCache
{
    /// <summary>Each scope read so far, with its unread shape, or <see langword="null"/> when it is none.</summary>
    private readonly Dictionary<object, UnreadShape?> _shapes = new(ReferenceEqualityComparer.Instance);

    /// <summary>Returns the type names of the scopes of <paramref name="record"/> that carry <paramref name="key"/> in a
    /// key/value shape <c>WithScopeProperty</c> does not read, each once, in scope order; or <see langword="null"/> when
    /// none does. See <see cref="ScopePropertyShape.WrongShapeScopeTypeNames"/>.</summary>
    /// <param name="record">The record.</param>
    /// <param name="key">The key.</param>
    /// <returns>The scope type names, or <see langword="null"/>.</returns>
    internal IReadOnlyList<string>? WrongShapeScopeTypeNames(FakeLogRecord record, string key)
    {
        List<string>? names = null;
        foreach (var scope in record.Scopes)
        {
            if (scope is not IEnumerable enumerable || ShapeOf(enumerable) is not { } shape || !shape.Holds(key))
                continue;

            names ??= [];
            if (!names.Exists(known => string.Equals(known, shape.Name, StringComparison.Ordinal)))
                names.Add(shape.Name);
        }

        return names;
    }

    /// <summary>Returns the unread shape <paramref name="scope"/> is, from the cache when it was asked before, or
    /// <see langword="null"/> when it is none.</summary>
    /// <param name="scope">The scope.</param>
    /// <returns>The shape, or <see langword="null"/>.</returns>
    private UnreadShape? ShapeOf(IEnumerable scope)
    {
        if (!_shapes.TryGetValue(scope, out var shape))
        {
            shape = ScopePropertyShape.UnreadShapeName(scope) is { } name ? new UnreadShape(scope, name) : null;
            _shapes.Add(scope, shape);
        }

        return shape;
    }

    /// <summary>A scope of a key/value shape <c>WithScopeProperty</c> does not read, with the keys asked for so far and
    /// whether it holds each.</summary>
    /// <param name="scope">The scope.</param>
    /// <param name="name">The name of its type.</param>
    private sealed class UnreadShape(IEnumerable scope, string name)
    {
        /// <summary>Each key asked for, compared ordinally, with whether the scope holds it.</summary>
        private readonly Dictionary<string, bool> _holds = new(StringComparer.Ordinal);

        /// <summary>Gets the name of the scope's type.</summary>
        internal string Name { get; } = name;

        /// <summary>Returns <see langword="true"/> when the scope holds <paramref name="key"/>, reading it only the
        /// first time the key is asked for.</summary>
        /// <param name="key">The key.</param>
        /// <returns><see langword="true"/> when the scope holds the key.</returns>
        internal bool Holds(string key)
        {
            if (!_holds.TryGetValue(key, out var holds))
            {
                holds = ScopePropertyShape.HoldsTextKey(scope, key);
                _holds.Add(key, holds);
            }

            return holds;
        }
    }
}
