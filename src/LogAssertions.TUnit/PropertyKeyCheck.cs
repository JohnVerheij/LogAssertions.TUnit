using System;
using System.Collections.Generic;
using System.Globalization;
using System.Linq;
using Microsoft.Extensions.Logging.Testing;

namespace LogAssertions.TUnit;

/// <summary>
/// Finds a property check that the records show cannot see its key: a <c>WithProperty</c> filter whose key none of the
/// collected records of the definitions a <c>Matching</c>, <c>MatchingAny</c> or <c>MatchingCall</c> filter of the same
/// conjunction admits carries. Such a check fails every record, or, with an expected value of <see langword="null"/> or a
/// predicate that accepts a missing value, passes every record without testing anything, so a chain that holds one says
/// so instead of counting. The check rests on the records alone: no record of the definitions, no check.
/// </summary>
internal static class PropertyKeyCheck
{
    /// <summary>Describes the first property check of <paramref name="filters"/> (a conjunction) whose key none of the
    /// records of a matched definition carries, or returns <see langword="null"/> when there is none. A conjunction nested
    /// with <c>All</c> or <c>MatchingAll</c> counts as part of it; a disjunction other than <c>MatchingAny</c> over
    /// definitions (a <c>MatchingAny</c> nested in one included), and a negation, do not. A group of definitions is checked only when the records of every definition of
    /// the group share their keys and the collector holds at least one record of every definition of the group: a
    /// definition without records says nothing about the keys its records would carry.</summary>
    /// <param name="filters">The filters of the conjunction.</param>
    /// <param name="records">The collected records: the evidence.</param>
    /// <returns>The explanation, or <see langword="null"/>.</returns>
    internal static string? Describe(IEnumerable<ILogRecordFilter> filters, IReadOnlyList<FakeLogRecord> records)
    {
        List<LogDefinition[]> groups = [];
        List<string> keys = [];
        Collect(filters, groups, keys);
        if (keys.Count is 0)
            return null;

        foreach (var group in groups.Where(static group => Array.TrueForAll(group, static definition => definition.RecordsShareKeys)))
        {
            var evidence = records.Where(record => Array.Exists(group, definition => definition.MatchesIdentity(record))).ToList();
            if (!Array.TrueForAll(group, definition => evidence.Exists(definition.MatchesIdentity)))
                continue;

            var missing = keys.Find(key => !evidence.Exists(record => Carries(record, key)));
            if (missing is not null)
                return Explain(missing, group, evidence);
        }

        return null;
    }

    /// <summary>Collects the definition groups (one per <c>Matching</c>, <c>MatchingAny</c> or <c>MatchingCall</c>
    /// filter) and the property keys of a conjunction, descending into nested conjunctions.</summary>
    /// <param name="filters">The filters of the conjunction.</param>
    /// <param name="groups">Receives the definitions each matching filter admits.</param>
    /// <param name="keys">Receives the keys of the property checks.</param>
    private static void Collect(IEnumerable<ILogRecordFilter> filters, List<LogDefinition[]> groups, List<string> keys)
    {
        foreach (var filter in filters)
        {
            if (filter is AndFilter conjunction)
                Collect(conjunction.Children, groups, keys);
            else if (filter is PropertyFilter property)
                keys.Add(property.Key);
            else if (Definitions(filter) is { } group)
                groups.Add(group);
        }
    }

    /// <summary>Returns the definitions a matching filter admits: the one of <c>Matching</c> or <c>MatchingCall</c>, or
    /// those of <c>MatchingAny</c> (a disjunction whose children all match a definition); <see langword="null"/> for any
    /// other filter.</summary>
    /// <param name="filter">The filter.</param>
    /// <returns>The definitions, or <see langword="null"/>.</returns>
    private static LogDefinition[]? Definitions(ILogRecordFilter filter) => filter switch
    {
        OrFilter any => AnyDefinitions(any),
        _ => DefinitionOf(filter) is { } definition ? [definition] : null,
    };

    /// <summary>Returns the definitions of a <c>MatchingAny</c> filter: a disjunction whose children all match a
    /// definition, with <c>Matching</c> or <c>MatchingCall</c>, or are such disjunctions themselves (a
    /// <c>MatchingAny</c> nested in one), each definition instance once; <see langword="null"/> for any other
    /// disjunction.</summary>
    /// <param name="any">The disjunction.</param>
    /// <returns>The definitions, or <see langword="null"/>.</returns>
    private static LogDefinition[]? AnyDefinitions(OrFilter any)
    {
        List<LogDefinition> definitions = [];
        return AddDefinitions(any, definitions) && definitions.Count > 0 ? [.. definitions] : null;
    }

    /// <summary>Adds the definitions of the children of <paramref name="any"/> to <paramref name="definitions"/>,
    /// descending into nested disjunctions; returns <see langword="false"/> at the first child that is neither a
    /// definition filter nor such a disjunction.</summary>
    /// <param name="any">The disjunction.</param>
    /// <param name="definitions">Receives the definitions, each instance once.</param>
    /// <returns><see langword="true"/> when every child matches a definition.</returns>
    private static bool AddDefinitions(OrFilter any, List<LogDefinition> definitions)
    {
        foreach (var child in any.Children)
        {
            if (child is OrFilter nested)
            {
                if (!AddDefinitions(nested, definitions))
                    return false;
            }
            else if (DefinitionOf(child) is { } definition)
            {
                if (!definitions.Contains(definition))
                    definitions.Add(definition);
            }
            else
            {
                return false;
            }
        }

        return true;
    }

    /// <summary>Returns the definition a <c>Matching</c> or <c>MatchingCall</c> filter matches; <see langword="null"/> for
    /// any other filter.</summary>
    /// <param name="filter">The filter.</param>
    /// <returns>The definition, or <see langword="null"/>.</returns>
    private static LogDefinition? DefinitionOf(ILogRecordFilter filter) => filter switch
    {
        DefinitionFilter matching => matching.Definition,
        CallFilter call => call.Definition,
        _ => null,
    };

    /// <summary>Returns <see langword="true"/> when <paramref name="record"/> carries a property under
    /// <paramref name="key"/>, whatever its value.</summary>
    /// <param name="record">The record.</param>
    /// <param name="key">The key.</param>
    /// <returns><see langword="true"/> when the record carries the key.</returns>
    private static bool Carries(FakeLogRecord record, string key)
        => RecordState.Pairs(record)?.Any(pair => string.Equals(pair.Key, key, StringComparison.Ordinal)) ?? false;

    /// <summary>Explains that none of the records of <paramref name="group"/> carries <paramref name="key"/>, with the
    /// keys they do carry.</summary>
    /// <param name="key">The property key.</param>
    /// <param name="group">The definitions a matching filter admits.</param>
    /// <param name="evidence">The records of those definitions.</param>
    /// <returns>The explanation, on one line.</returns>
    private static string Explain(string key, LogDefinition[] group, List<FakeLogRecord> evidence)
    {
        var lead = "WithProperty key \"" + key + "\" is carried by none of the "
            + evidence.Count.ToString(CultureInfo.InvariantCulture) + " record(s) of the matched ";
        var text = group.Length is 1
            ? lead + "definition " + group[0].ToString() + " (their keys: " + KeysOf(evidence) + ")"
            : lead + "definitions (" + string.Join("; ", group.Select(definition => Detail(definition, evidence))) + ")";
        return LogAssertionRendering.SingleLine(text);
    }

    /// <summary>Describes one definition of a <c>MatchingAny</c> group: its records and their keys.</summary>
    /// <param name="definition">The definition.</param>
    /// <param name="evidence">The records of the group.</param>
    /// <returns>The description.</returns>
    private static string Detail(LogDefinition definition, List<FakeLogRecord> evidence)
    {
        var own = evidence.FindAll(definition.MatchesIdentity);
        return definition.ToString() + ": " + own.Count.ToString(CultureInfo.InvariantCulture) + " record(s), keys " + KeysOf(own);
    }

    /// <summary>Lists the keys the records carry, each once, in the order they first appear; the template's key
    /// excluded.</summary>
    /// <param name="records">The records.</param>
    /// <returns>The keys, comma-separated, or <c>none</c>.</returns>
    private static string KeysOf(List<FakeLogRecord> records)
    {
        var keys = records
            .SelectMany(static record => RecordState.Pairs(record) ?? [])
            .Select(static pair => pair.Key)
            .Where(static key => !string.Equals(key, LogAssertionRendering.OriginalFormatKey, StringComparison.Ordinal))
            .Distinct(StringComparer.Ordinal)
            .ToList();
        return keys.Count is 0 ? "none" : string.Join(", ", keys);
    }
}
