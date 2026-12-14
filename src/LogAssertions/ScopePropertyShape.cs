using System;
using System.Collections.Generic;
using System.Globalization;
using System.Linq;
using Microsoft.Extensions.Logging.Testing;

namespace LogAssertions;

/// <summary>
/// Explains when a scope carries a key in a shape <see cref="LogFilter.WithScopeProperty(string)"/> and
/// <see cref="FakeLogRecordScopeExtensions.GetScopeValue{T}"/> do not read.
/// </summary>
internal static class ScopePropertyShape
{
    /// <summary>Why scopes that are not <c>IEnumerable&lt;KeyValuePair&lt;string, object?&gt;&gt;</c> do not count.</summary>
    internal const string WhyNotCounted =
        "OpenTelemetry and the JSON console formatter export a scope as structured properties only when it is an IEnumerable<KeyValuePair<string, object?>>; any other scope is written as one text value, so a match on another shape would pass in a test while production loses the property.";

    /// <summary>What to log instead.</summary>
    internal const string SuggestMaterializedObjectPairs =
        "Use Dictionary<string, object?> (or a list of KeyValuePair<string, object?> pairs) for the scope.";

    /// <summary>Returns <see langword="true"/> when at least one active scope of <paramref name="record"/> is a
    /// sequence of <c>KeyValuePair&lt;string, object?&gt;</c> that carries <paramref name="key"/>.</summary>
    /// <param name="record">The record.</param>
    /// <param name="key">The key.</param>
    /// <returns><see langword="true"/> when a readable pair scope carries the key.</returns>
    internal static bool PairScopesCarryKey(FakeLogRecord record, string key)
    {
        foreach (var scope in record.Scopes)
        {
            if (scope is IEnumerable<KeyValuePair<string, object?>> pairs
                && pairs.Any(pair => string.Equals(pair.Key, key, StringComparison.Ordinal)))
            {
                return true;
            }
        }

        return false;
    }

    /// <summary>Returns the type name of a scope that carries <paramref name="key"/> as a key/value shape this stack
    /// does not match but <see cref="ValueShapes.PairSequence"/> can read, or <see langword="null"/>.</summary>
    /// <param name="record">The record.</param>
    /// <param name="key">The key.</param>
    /// <returns>The scope type name, or <see langword="null"/>.</returns>
    internal static string? WrongShapeScopeTypeName(FakeLogRecord record, string key)
    {
        foreach (var scope in record.Scopes)
        {
            if (scope is null or IEnumerable<KeyValuePair<string, object?>>)
                continue;

            if (CarriesKeyInUnreadKeyValueShape(scope, key))
                return scope.GetType().Name;
        }

        return null;
    }

    /// <summary>Returns a note for <paramref name="record"/> when it carries <paramref name="key"/> only in a scope
    /// shape that <c>WithScopeProperty</c> does not read, or <see langword="null"/>.</summary>
    /// <param name="record">The record.</param>
    /// <param name="key">The key.</param>
    /// <returns>The note line, or <see langword="null"/>.</returns>
    internal static string? NoteWhenWrongShapeOnly(FakeLogRecord record, string key)
    {
        if (PairScopesCarryKey(record, key))
            return null;

        var typeName = WrongShapeScopeTypeName(record, key);
        return typeName is null ? null : NoteLine(key, typeName);
    }

    /// <summary>Returns the message for <see cref="FakeLogRecordScopeExtensions.GetScopeValue{T}"/> when no readable pair
    /// scope carries <paramref name="key"/> but another scope shape does.</summary>
    /// <param name="key">The key, already capped for display inside quotes in the caller when needed.</param>
    /// <param name="scopeTypeName">The scope type name.</param>
    /// <returns>The message.</returns>
    internal static string GetScopeValueWrongShapeMessage(string key, string scopeTypeName)
        => LogAssertionRendering.SingleLine(
            "No scope of the record carries the key \"" + key + "\" as a KeyValuePair<string, object?> pair: a scope of type "
            + scopeTypeName + " carries it, which GetScopeValue and WithScopeProperty do not read. " + WhyNotCounted + " "
            + SuggestMaterializedObjectPairs);

    /// <summary>Returns the headline for <c>WithScopeProperty</c> when records carry <paramref name="key"/> only in a
    /// scope shape the filter does not read.</summary>
    /// <param name="key">The scope-property key.</param>
    /// <param name="scopeTypeName">The scope type name.</param>
    /// <param name="recordCount">How many records carry the key in that shape.</param>
    /// <returns>The explanation, on one line.</returns>
    internal static string WithScopePropertyWrongShapeHeadline(string key, string scopeTypeName, int recordCount)
    {
        var count = recordCount.ToString(CultureInfo.InvariantCulture);
        var text = "WithScopeProperty key \"" + key + "\" is not carried as a KeyValuePair<string, object?> pair: "
            + count + " captured record(s) carry it in a scope of type " + scopeTypeName
            + ", which WithScopeProperty does not read. " + WhyNotCounted + " " + SuggestMaterializedObjectPairs;
        return LogAssertionRendering.SingleLine(text);
    }

    /// <summary>Returns <see langword="true"/> when <paramref name="scope"/> is not a pair scope but
    /// <see cref="ValueShapes.Pairs"/> can read a pair with <paramref name="key"/>.</summary>
    /// <param name="scope">The scope.</param>
    /// <param name="key">The key.</param>
    /// <returns><see langword="true"/> when the scope carries the key in an unread shape.</returns>
    private static bool CarriesKeyInUnreadKeyValueShape(object scope, string key)
    {
        var read = ValueShapes.Pairs(scope, LogAssertionRendering.ScopeItemLimit, scope: true);
        if (read is null)
            return false;

        return read.Taken.Any(pair => string.Equals(pair.Key, key, StringComparison.Ordinal));
    }

    /// <summary>Returns the note line under one record in a failure snapshot.</summary>
    /// <param name="key">The key.</param>
    /// <param name="scopeTypeName">The unread scope type.</param>
    /// <returns>The note.</returns>
    private static string NoteLine(string key, string scopeTypeName)
    {
        var shown = LogAssertionRendering.SingleLine(LogAssertionRendering.Cap(key));
        return "scope key \"" + shown + "\" is carried only in " + scopeTypeName + ", which WithScopeProperty does not read; "
            + SuggestMaterializedObjectPairs;
    }
}
