using System;
using System.Collections.Generic;
using System.Collections.Immutable;
using System.Linq;
using Microsoft.CodeAnalysis.Operations;

namespace LogAssertions.Generator;

/// <summary>The level filters of a log assertion, as far as their levels are constants.</summary>
internal static class LevelFilter
{
    /// <summary>The levels of the entry points that set one: <c>LogLevel.Warning</c> and <c>LogLevel.Error</c>.</summary>
    private static readonly ImmutableDictionary<string, int> EntryPoints = ImmutableDictionary<string, int>.Empty
        .WithComparers(StringComparer.Ordinal)
        .Add("HasLoggedWarningOrAbove", 3)
        .Add("HasLoggedErrorOrAbove", 4);

    /// <summary>The filters by name, each as whether a record at a level (the first argument) passes the level the call
    /// sets (the second).</summary>
    private static readonly ImmutableDictionary<string, Func<int, int, bool>> Filters = ImmutableDictionary<string, Func<int, int, bool>>.Empty
        .WithComparers(StringComparer.Ordinal)
        .Add("HasLoggedWarningOrAbove", static (logged, lowest) => logged >= lowest)
        .Add("HasLoggedErrorOrAbove", static (logged, lowest) => logged >= lowest)
        .Add("AtLevel", static (logged, exact) => logged == exact)
        .Add("AtLevelOrAbove", static (logged, lowest) => logged >= lowest)
        .Add("AtLevelOrBelow", static (logged, highest) => logged <= highest)
        .Add("NotAtLevel", static (logged, excluded) => logged != excluded)
        .Add("ExcludingLevel", static (logged, excluded) => logged != excluded);

    /// <summary>Returns whether a record at a level can pass a call: <see langword="false"/> only for a level filter with a
    /// constant that excludes it.</summary>
    /// <param name="call">A call of the check.</param>
    /// <param name="level">The level a method logs at, or <see langword="null"/> when a parameter gives it.</param>
    /// <returns>Whether the record can pass.</returns>
    internal static bool Admits(IInvocationOperation call, int? level)
    {
        var name = call.TargetMethod.Name;
        if (level is not { } logged)
            return true;

        if (LogChain.Calls(call, "AtAnyLevel"))
            return AdmitsAny(LogChain.ElementsOf(call, 0).Select(static element => element.ConstantValue.Value as int?).ToList(), logged);

        if (!Filters.TryGetValue(name, out var admits))
            return true;

        var set = EntryPoints.TryGetValue(name, out var fixedLevel) ? fixedLevel : LogChain.ConstantOf(call, 0) as int?;
        return set is not { } constant || admits(logged, constant);
    }

    /// <summary>Returns whether a call is a level filter whose levels are all constants.</summary>
    /// <param name="call">A call of the check.</param>
    /// <returns><see langword="true"/> for such a filter.</returns>
    internal static bool Reads(IInvocationOperation call)
        => LogChain.Calls(call, "AtAnyLevel")
            ? LogChain.ElementsOf(call, 0) is { Length: > 0 } levels && levels.All(static level => level.ConstantValue.HasValue)
            : Filters.ContainsKey(call.TargetMethod.Name) && LogChain.ConstantOf(call, 0) is not null;

    /// <summary>Returns whether a record at a level can pass a list of levels.</summary>
    /// <param name="levels">The levels, each <see langword="null"/> when it is not a constant; empty when the call does not
    /// show them.</param>
    /// <param name="logged">The level the record is at.</param>
    /// <returns>Whether the record can pass.</returns>
    private static bool AdmitsAny(List<int?> levels, int logged)
        => levels.Count is 0 || levels.Exists(level => level is not { } constant || constant == logged);
}
