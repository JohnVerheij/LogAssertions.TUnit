using System;
using System.Collections.Generic;
using System.ComponentModel;
using System.Globalization;
using System.Linq;
using System.Text;
using System.Text.RegularExpressions;
using Microsoft.Extensions.Logging;
using Microsoft.Extensions.Logging.Testing;
using TUnit.Assertions.Core;

namespace LogAssertions.TUnit;

/// <summary>
/// Shared base class for <see cref="HasLoggedAssertion"/>, <see cref="HasNotLoggedAssertion"/>,
/// <see cref="HasLoggedSequenceAssertion"/>, and <see cref="WillLogAssertion"/>. Implements the filter chain (level, message,
/// exception, structured-state, scope, event, and arbitrary-predicate filters) and the
/// failure-message snapshot rendering. Derived classes own count-expectation semantics and
/// the <c>[AssertionExtension]</c> attribute that registers the entry-point name.
/// </summary>
/// <typeparam name="TSelf">The derived assertion type, returned from filter methods to enable fluent chaining.</typeparam>
/// <remarks>
/// <para>
/// <b>Not for external derivation.</b> This type is public only because the curiously-recurring
/// template pattern (CRTP) used here requires public visibility wherever the public sealed
/// derived classes (<see cref="HasLoggedAssertion"/> etc.) appear. The shape of this base
/// class: protected members, virtual hooks, internal helpers: is implementation detail
/// and may change in any release. Do not derive from it; do not reference its protected
/// members from outside this assembly. The supported public surface is the entry-point
/// extension methods on <c>FakeLogCollector</c> plus the fluent chain methods returning
/// <typeparamref name="TSelf"/>.
/// </para>
/// <para>
/// See the README "Stability intent (pre-1.0)" section for the full surface-stability contract.
/// </para>
/// </remarks>
[EditorBrowsable(EditorBrowsableState.Never)]
public abstract class LogAssertionBase<TSelf> : Assertion<FakeLogCollector>
    where TSelf : LogAssertionBase<TSelf>
{
    /// <summary>What a floor failure advises: the floor is the minimum level of whichever call built the capture.</summary>
    private const string FloorAdvice =
        "Lower the capture floor (the minimum level passed to LogCollectorBuilder.Create, CreateTeed, AddFakeLogging or "
        + "AddTeedFakeLogging) or assert at a captured level.";

    private readonly List<ILogRecordFilter> _filters = [];

    /// <summary>
    /// The exact set of log levels a record could carry and still satisfy the chain's level filters.
    /// Starts at every capturable level (<see cref="LogLevel.None"/> is not a loggable level, so it is
    /// excluded) and is narrowed by each level filter: intersection for the inclusive filters (exact /
    /// at-or-above / at-or-below / any-of) and removal for the exclusion filters (not-at-level). Used to
    /// detect a vacuous below-capture-floor assertion (G5): when this set is non-empty but every level
    /// in it sits below the capture floor, no matching record could have been captured. An empty set
    /// means the level filters are contradictory (empty for their own reason), so the floor guard stays
    /// silent.
    /// </summary>
    private readonly HashSet<LogLevel> _matchableLevels =
        [LogLevel.Trace, LogLevel.Debug, LogLevel.Information, LogLevel.Warning, LogLevel.Error, LogLevel.Critical];

    /// <summary>The failure of the last check that did not pass, as TUnit reports it. Read by the value-returning
    /// terminators: inside <c>Assert.Multiple()</c> TUnit records a failure instead of throwing it, so they have no
    /// match to return and name this failure instead.</summary>
    private string? _failure;

    /// <summary>Initializes the base assertion with the supplied TUnit context.</summary>
    /// <param name="context">The assertion context supplied by TUnit.</param>
    protected LogAssertionBase(AssertionContext<FakeLogCollector> context) : base(context) { }

    /// <summary>A caller-supplied value as it reads inside a C# string literal in the expression text, so a quote,
    /// backslash, or line break in it cannot break the expression line.</summary>
    /// <typeparam name="T">The value type.</typeparam>
    /// <param name="value">The value, formatted with the invariant culture. <see langword="null"/> is the empty text, and
    /// so is a value whose <see cref="object.ToString"/> returns <see langword="null"/>, which
    /// <c>Convert.ToString(object, IFormatProvider)</c> passes through.</param>
    /// <returns>The escaped text.</returns>
    private static string Lit<T>(T value)
        => LogAssertionRendering.EscapeLiteral(Convert.ToString(value, CultureInfo.InvariantCulture) ?? string.Empty);

    /// <summary>Intersects <see cref="_matchableLevels"/> with the levels an inclusive level filter
    /// admits (the chain's matchable set is the intersection of its level filters).</summary>
    /// <param name="admits">Returns <see langword="true"/> for a level the filter keeps.</param>
    private void RestrictMatchableLevels(Func<LogLevel, bool> admits)
        => _matchableLevels.RemoveWhere(level => !admits(level));

    /// <summary>
    /// Detects a vacuous assertion: one whose level filters restrict it to records at or below a level
    /// the collector's capture floor filtered out, so no such record was ever captured and a
    /// "not logged" check would pass for the wrong reason. Returns the explanatory message when so.
    /// </summary>
    /// <param name="collector">The collector under assertion.</param>
    /// <param name="message">The failure message when this returns <see langword="true"/>.</param>
    /// <returns><see langword="true"/> when the assertion is vacuous against the registered floor.</returns>
    private protected bool TryDescribeVacuousFloor(
        FakeLogCollector collector, [System.Diagnostics.CodeAnalysis.NotNullWhen(true)] out string? message)
    {
        if (TryGetUncapturedLevels(collector, out var highest, out var floor))
        {
            message = string.Format(
                CultureInfo.InvariantCulture,
                "this assertion only matches records at level {0} or below, while the collector's capture floor is {1}, "
                + "so records below {1} were never captured and the check is vacuously true. "
                + FloorAdvice,
                highest,
                floor);
            return true;
        }

        message = null;
        return false;
    }

    /// <summary>
    /// Detects a chain that needs a matching record its levels can never produce, because every level it could match
    /// sits below the collector's capture floor. Returns the explanation when so; a waiting assertion fails at once
    /// with it, and a counting one adds it to its failure.
    /// </summary>
    /// <param name="collector">The collector under assertion.</param>
    /// <param name="message">The explanation when this returns <see langword="true"/>.</param>
    /// <returns><see langword="true"/> when no record the chain matches can have been captured.</returns>
    private protected bool TryDescribeUncapturedFloor(
        FakeLogCollector collector, [System.Diagnostics.CodeAnalysis.NotNullWhen(true)] out string? message)
    {
        if (TryGetUncapturedLevels(collector, out var highest, out var floor))
        {
            message = string.Format(
                CultureInfo.InvariantCulture,
                "this assertion only matches records at level {0} or below, while the collector's capture floor is {1}, "
                + "so no such record was captured. "
                + FloorAdvice,
                highest,
                floor);
            return true;
        }

        message = null;
        return false;
    }

    /// <summary>Returns <see langword="true"/> when every level the chain could match sits below the collector's
    /// registered capture floor.</summary>
    /// <param name="collector">The collector under assertion.</param>
    /// <param name="highest">The highest level the chain could match, when this returns <see langword="true"/>.</param>
    /// <param name="floor">The registered capture floor.</param>
    /// <returns><see langword="true"/> when no level the chain could match was captured.</returns>
    private bool TryGetUncapturedLevels(FakeLogCollector collector, out LogLevel highest, out LogLevel floor)
    {
        // Only blame the floor when the matchable set is non-empty (the level filters are not
        // contradictory) and its highest level still sits below the floor, so every level the chain
        // could match was filtered out by the floor. An empty set is empty for its own reason
        // (contradictory or exclusionary filters), so reporting a below-floor vacuity there would be
        // the wrong explanation.
        if (LogCaptureFloorRegistry.TryGetFloor(collector, out floor)
            && _matchableLevels.Count > 0
            && _matchableLevels.Max() < floor)
        {
            highest = _matchableLevels.Max();
            return true;
        }

        highest = LogLevel.None;
        return false;
    }

    /// <summary>Keeps the failure message of <paramref name="result"/>, as TUnit reports it, when the check did not
    /// pass.</summary>
    /// <param name="result">The outcome of the check.</param>
    /// <returns><paramref name="result"/>, unchanged.</returns>
    private protected AssertionResult RememberFailure(AssertionResult result)
    {
        if (!result.IsPassed)
            _failure = CreateException(result).Message;
        return result;
    }

    /// <summary>Creates the exception a value-returning terminator throws when the assertion did not pass and did not
    /// throw either: inside <c>Assert.Multiple()</c>, TUnit records the failure, lets the test go on, and reports the
    /// failure when the scope ends.</summary>
    /// <param name="terminator">The terminator, for example <c>GetMatch()</c>.</param>
    /// <returns>The exception; its message names the recorded failure.</returns>
    private protected InvalidOperationException NoMatchAfterRecordedFailure(string terminator) => new(
        $"{terminator} has no match to return: the assertion failed inside Assert.Multiple(), which records the failure instead of throwing it. The failure:{Environment.NewLine}{_failure}");

    /// <summary>Describes a <c>WithProperty</c> check of the chain whose key none of the collected records of a
    /// definition the chain matches (<c>Matching</c>, <c>MatchingAny</c> or <c>MatchingCall</c>) carries, so the check
    /// cannot test it; or returns <see langword="null"/>, also when the collector holds no record of those
    /// definitions. A failing assertion names it in place of the count.</summary>
    /// <param name="snapshot">The collected records.</param>
    /// <returns>The explanation, or <see langword="null"/>.</returns>
    private protected string? DescribeUnreachableKey(IReadOnlyList<FakeLogRecord> snapshot) => PropertyKeyCheck.Describe(_filters, snapshot);

    /// <summary>Returns <paramref name="headline"/> of a failure with too few matches, or of one in place of the count,
    /// followed, one line per key, by how many captured records carry each <c>WithScopeProperty</c> key of the chain in
    /// a scope shape the filter does not read, for the keys any record carries so. Called only once the assertion has
    /// failed; reads scopes only, never a filter of the chain.</summary>
    /// <param name="headline">The headline of the failure.</param>
    /// <param name="snapshot">The collected records.</param>
    /// <returns>The headline, with the lines when there are any.</returns>
    private protected string WithUnreadScopeShape(string headline, IReadOnlyList<FakeLogRecord> snapshot)
        => ScopePropertyShapeCheck.WithLines(headline, _filters, snapshot);

    /// <summary>The filters of the whole chain, for the notes under the records of a failure; a sequence gives the
    /// filters of all its steps.</summary>
    private protected virtual IEnumerable<ILogRecordFilter> ChainFilters => _filters;

    /// <summary>Returns the notes to write under each listed record of a failure: where each <c>ContainingAnywhere</c>
    /// substring of the chain occurs in it, and each <c>WithScopeProperty</c> key of <paramref name="scopeFilters"/> the
    /// record carries in a scope shape the filter does not read (a scope the records share is read once for all of
    /// them). <see langword="null"/> when there is no such filter.</summary>
    /// <param name="scopeFilters">The filters whose scope-property keys get a note: the chain's, or the failed step's of
    /// a sequence.</param>
    /// <returns>The notes, or <see langword="null"/>.</returns>
    private protected Func<FakeLogRecord, IEnumerable<string>>? RecordNotes(IReadOnlyList<ILogRecordFilter> scopeFilters)
    {
        AnywhereFilter[] anywhere = [.. AnywhereFilter.In(ChainFilters)];
        ScopePropertyFilter[] scope = ScopePropertyFilter.AnyIn(scopeFilters) ? [.. ScopePropertyFilter.In(scopeFilters)] : [];
        if (anywhere.Length is 0 && scope.Length is 0)
            return null;

        ScopeShapeCache shapes = new();
        return record => anywhere.Select(filter => filter.FoundIn(record))
            .Concat(scope.Select(filter => filter.NoteFor(record, shapes)).Distinct(StringComparer.Ordinal))
            .OfType<string>();
    }

    /// <summary>Renders <paramref name="headline"/>, a blank line, the total count, and the captured records (the last 50,
    /// as <see cref="AppendCapturedRecords"/> writes them), with the chain's notes under each record.</summary>
    /// <param name="headline">The first line of the failure.</param>
    /// <param name="snapshot">All captured records.</param>
    /// <returns>The multi-line failure message body.</returns>
    private protected string BuildChainFailureMessage(string headline, IReadOnlyList<FakeLogRecord> snapshot)
        => LogAssertionRendering.WithCapturedRecords(headline, snapshot, RecordNotes(_filters));

    /// <summary>Renders a failure that had matching records: when the captured records the failure lists (the last 50)
    /// show every match, the usual message; otherwise (an older match would be hidden) the matching records themselves,
    /// capped as the captured records are, so a matching record is always visible. With the chain's notes under each
    /// record.</summary>
    /// <param name="headline">The first line of the failure.</param>
    /// <param name="matches">The matching records, in capture order.</param>
    /// <param name="snapshot">All captured records.</param>
    /// <returns>The multi-line failure message body.</returns>
    private protected string BuildMatchesFailureMessage(
        string headline, IReadOnlyList<FakeLogRecord> matches, IReadOnlyList<FakeLogRecord> snapshot)
    {
        var shownFrom = Math.Max(0, snapshot.Count - LogAssertionRendering.FailureRecordLimit);
        if (matches.Count is 0 || snapshot.Skip(shownFrom).Contains(matches[0], ReferenceEqualityComparer.Instance))
            return BuildChainFailureMessage(headline, snapshot);

        StringBuilder sb = new();
        sb.Append(headline)
            .AppendLine()
            .AppendLine()
            .Append(CultureInfo.InvariantCulture, $"Matching records ({matches.Count} of {snapshot.Count} captured):")
            .AppendLine();
        AppendChainRecords(sb, matches);
        return sb.ToString();
    }

    /// <summary>Appends records as <see cref="AppendCapturedRecords"/> does, with the chain's notes under each
    /// record.</summary>
    /// <param name="sb">The target string builder.</param>
    /// <param name="records">The records.</param>
    /// <param name="scopeFilters">The filters whose scope-property keys get a note; the chain's when
    /// <see langword="null"/>.</param>
    private protected void AppendChainRecords(StringBuilder sb, IReadOnlyList<FakeLogRecord> records, IReadOnlyList<ILogRecordFilter>? scopeFilters = null)
        => LogAssertionRendering.AppendFailureRecords(sb, records, RecordNotes(scopeFilters ?? _filters));

    /// <summary>The chain's filters as one filter (a conjunction; with no filters it matches every record).</summary>
    /// <returns>The combined filter.</returns>
    private protected ILogRecordFilter CombinedFilter() => LogFilter.All([.. _filters]);

    /// <summary>
    /// Returns <see langword="this"/> typed as <typeparamref name="TSelf"/> for fluent
    /// chaining. The CRTP constraint <c>where TSelf : LogAssertionBase&lt;TSelf&gt;</c>
    /// makes the cast safe in well-formed consumer code; an <see cref="InvalidCastException"/>
    /// surfaces at the first chain call if a deriving type violates the constraint, so the
    /// failure is loud and immediate rather than a silent reinterpretation. A single
    /// <c>[SuppressMessage]</c> on this property satisfies Meziantou's MA0181 for every
    /// fluent-chain method returning <typeparamref name="TSelf"/>.
    /// </summary>
    [System.Diagnostics.CodeAnalysis.SuppressMessage("MeziantouAnalyzer", "MA0181:Do not use cast", Justification = "CRTP self-reference: the cast is fail-fast on a misconfigured derived type; a runtime InvalidCastException is preferable to a silent Unsafe.As reinterpretation.")]
    private TSelf Self => (TSelf)this;

    /// <summary>
    /// Records a filter. Default implementation appends to the shared filter chain used by
    /// single-match assertions; <see cref="HasLoggedSequenceAssertion"/> overrides this to
    /// route filters into the current sequence step.
    /// </summary>
    /// <param name="filter">The filter to add.</param>
    /// <exception cref="ArgumentNullException"><paramref name="filter"/> is <see langword="null"/>.</exception>
    protected virtual void AddFilter(ILogRecordFilter filter)
    {
        ArgumentNullException.ThrowIfNull(filter);
        _filters.Add(filter);
    }

    /// <summary>Filters to records at the specified <paramref name="level"/>.</summary>
    /// <param name="level">The exact log level to match.</param>
    /// <returns>This assertion for chaining.</returns>
    public TSelf AtLevel(LogLevel level)
    {
        AddFilter(LogFilter.AtLevel(level));
        RestrictMatchableLevels(matchable => matchable == level);
        Context.ExpressionBuilder.Append(CultureInfo.InvariantCulture, $".AtLevel({level})");
        return Self;
    }

    /// <summary>Filters to records whose level is greater than or equal to <paramref name="level"/>.</summary>
    /// <param name="level">The minimum log level to match (inclusive).</param>
    /// <returns>This assertion for chaining.</returns>
    public TSelf AtLevelOrAbove(LogLevel level)
    {
        AddFilter(LogFilter.AtLevelOrAbove(level));
        RestrictMatchableLevels(matchable => matchable >= level);
        Context.ExpressionBuilder.Append(CultureInfo.InvariantCulture, $".AtLevelOrAbove({level})");
        return Self;
    }

    /// <summary>Filters to records whose level is less than or equal to <paramref name="level"/>.</summary>
    /// <param name="level">The maximum log level to match (inclusive).</param>
    /// <returns>This assertion for chaining.</returns>
    public TSelf AtLevelOrBelow(LogLevel level)
    {
        AddFilter(LogFilter.AtLevelOrBelow(level));
        RestrictMatchableLevels(matchable => matchable <= level);
        Context.ExpressionBuilder.Append(CultureInfo.InvariantCulture, $".AtLevelOrBelow({level})");
        return Self;
    }

    /// <summary>Filters to records whose level is one of <paramref name="levels"/>.</summary>
    /// <param name="levels">The set of log levels to match. Must be non-null.</param>
    /// <returns>This assertion for chaining.</returns>
    /// <exception cref="ArgumentNullException"><paramref name="levels"/> is <see langword="null"/>.</exception>
    public TSelf AtAnyLevel(params LogLevel[] levels)
    {
        AddFilter(LogFilter.AtLevel(levels));
        RestrictMatchableLevels(level => levels.Contains(level));
        Context.ExpressionBuilder.Append(".AtAnyLevel(...)");
        return Self;
    }

    /// <summary>
    /// Filters to records whose message contains <paramref name="substring"/> using the specified
    /// <paramref name="comparison"/>. The comparison is explicit by design: pass
    /// <see cref="StringComparison.Ordinal"/> for the most common case.
    /// </summary>
    /// <param name="substring">The substring to search for. Must be non-null.</param>
    /// <param name="comparison">The string comparison to apply.</param>
    /// <returns>This assertion for chaining.</returns>
    /// <exception cref="ArgumentNullException"><paramref name="substring"/> is <see langword="null"/>.</exception>
    public TSelf Containing(string substring, StringComparison comparison)
    {
        AddFilter(LogFilter.Containing(substring, comparison));
        Context.ExpressionBuilder.Append(CultureInfo.InvariantCulture, $".Containing(\"{Lit(substring)}\", {comparison})");
        return Self;
    }

    /// <summary>Filters to records whose message contains every one of <paramref name="substrings"/>.</summary>
    /// <param name="comparison">The string comparison to apply.</param>
    /// <param name="substrings">The substrings; the message must contain all of them.</param>
    /// <returns>This assertion for chaining.</returns>
    /// <exception cref="ArgumentNullException"><paramref name="substrings"/> is <see langword="null"/>.</exception>
    public TSelf ContainingAll(StringComparison comparison, params string[] substrings)
    {
        AddFilter(LogFilter.ContainingAll(comparison, substrings));
        Context.ExpressionBuilder.Append(CultureInfo.InvariantCulture, $".ContainingAll({comparison}, ...)");
        return Self;
    }

    /// <summary>Filters to records whose message contains at least one of <paramref name="substrings"/>.</summary>
    /// <param name="comparison">The string comparison to apply.</param>
    /// <param name="substrings">The substrings; the message must contain at least one.</param>
    /// <returns>This assertion for chaining.</returns>
    /// <exception cref="ArgumentNullException"><paramref name="substrings"/> is <see langword="null"/>.</exception>
    public TSelf ContainingAny(StringComparison comparison, params string[] substrings)
    {
        AddFilter(LogFilter.ContainingAny(comparison, substrings));
        Context.ExpressionBuilder.Append(CultureInfo.InvariantCulture, $".ContainingAny({comparison}, ...)");
        return Self;
    }

    /// <summary>
    /// Filters to records that carry <paramref name="substring"/> anywhere: in the formatted message, in a structured property
    /// value, in a scope, or in the message of an exception. <see cref="Containing"/> searches the formatted message only;
    /// a secret logged as a property the template does not use, in a scope, or in an inner exception's message escapes
    /// it. The main use: <c>HasNotLogged().ContainingAnywhere(secret, StringComparison.Ordinal)</c>.
    /// </summary>
    /// <param name="substring">The substring to look for. Must be non-null.</param>
    /// <param name="comparison">The string comparison to apply.</param>
    /// <returns>This assertion for chaining.</returns>
    /// <remarks>What is searched is listed on <see cref="LogFilter.ContainingAnywhere"/>: property and scope keys, the
    /// category, and the event name are not. A failure names, under each listed record, where the substring was found
    /// (<c>found "hunter2" in: property Password, exception FormatException (inner, depth 1)</c>).</remarks>
    /// <exception cref="ArgumentNullException"><paramref name="substring"/> is <see langword="null"/>.</exception>
    public TSelf ContainingAnywhere(string substring, StringComparison comparison)
    {
        AddFilter(LogFilter.ContainingAnywhere(substring, comparison));
        Context.ExpressionBuilder.Append(CultureInfo.InvariantCulture, $".ContainingAnywhere(\"{Lit(substring)}\", {comparison})");
        return Self;
    }

    /// <summary>
    /// Filters to records produced by the given <paramref name="definition"/>: equal event ID
    /// (numeric ID plus name) and equal message template. Argument values and level are not
    /// compared: chain <c>WithProperty</c> to pin specific placeholder values and <c>AtLevel</c>
    /// when the level matters. Take the definition from the generated definitions
    /// (<see cref="GenerateLogDefinitionsAttribute"/>), or capture it once in a <c>static readonly</c>
    /// field via <see cref="LogDefinition.Capture"/> (the capture lambda's argument values are throwaway).
    /// </summary>
    /// <param name="definition">The definition. Must be non-null.</param>
    /// <returns>This assertion for chaining.</returns>
    /// <exception cref="ArgumentNullException"><paramref name="definition"/> is <see langword="null"/>.</exception>
    public TSelf Matching(LogDefinition definition)
    {
        ArgumentNullException.ThrowIfNull(definition);
        AddFilter(LogFilter.Matching(definition));
        Context.ExpressionBuilder.Append(CultureInfo.InvariantCulture, $".Matching({LogAssertionRendering.EscapeLineBreaks(definition.ToString())})");
        return Self;
    }

    /// <summary>Filters to records whose message matches the regular expression <paramref name="pattern"/>.</summary>
    /// <param name="pattern">The compiled regex. Must be non-null.</param>
    /// <returns>This assertion for chaining.</returns>
    /// <exception cref="ArgumentNullException"><paramref name="pattern"/> is <see langword="null"/>.</exception>
    public TSelf Matching(Regex pattern)
    {
        AddFilter(LogFilter.Matching(pattern));
        Context.ExpressionBuilder.Append(".Matching(/regex/)");
        return Self;
    }

    /// <summary>
    /// Filters to records matching the log call performed by <paramref name="call"/> exactly:
    /// the definition's identity plus every placeholder value plus the exception (both absent,
    /// or same runtime type and equal message). The lambda is invoked once against a probe
    /// logger at chain-build time; pass the exact argument values the production code is
    /// expected to have logged. Level is not compared. Prefer
    /// <see cref="Matching(LogDefinition)"/> plus <c>WithProperty</c> when only some argument
    /// values are deterministic.
    /// </summary>
    /// <param name="call">A delegate performing exactly one log call with the expected argument
    /// values. Must be non-null.</param>
    /// <returns>This assertion for chaining.</returns>
    /// <exception cref="ArgumentNullException"><paramref name="call"/> is <see langword="null"/>.</exception>
    /// <exception cref="ArgumentException">The supplied delegate logged zero or multiple records
    /// (thrown by <see cref="LogCall.Capture"/>).</exception>
    public TSelf MatchingCall(Action<ILogger> call)
    {
        ArgumentNullException.ThrowIfNull(call);
        var captured = LogCall.Capture(call);
        AddFilter(LogFilter.MatchingCall(captured));
        Context.ExpressionBuilder.Append(CultureInfo.InvariantCulture, $".MatchingCall({LogAssertionRendering.EscapeLineBreaks(captured.ToString())})");
        return Self;
    }

    /// <summary>Filters to records whose message satisfies <paramref name="predicate"/>.</summary>
    /// <param name="predicate">A predicate applied to the log message. Must be non-null.</param>
    /// <returns>This assertion for chaining.</returns>
    /// <exception cref="ArgumentNullException"><paramref name="predicate"/> is <see langword="null"/>.</exception>
    public TSelf WithMessage(Func<string, bool> predicate)
    {
        AddFilter(LogFilter.WithMessage(predicate));
        Context.ExpressionBuilder.Append(".WithMessage(predicate)");
        return Self;
    }

    /// <summary>
    /// Filters to records whose original message template (the pre-substitution form, e.g.
    /// <c>"Order {OrderId} processed"</c>) equals <paramref name="template"/> exactly (ordinal).
    /// </summary>
    /// <param name="template">The exact message template to match. Must be non-null.</param>
    /// <returns>This assertion for chaining.</returns>
    /// <exception cref="ArgumentNullException"><paramref name="template"/> is <see langword="null"/>.</exception>
    public TSelf WithMessageTemplate(string template)
    {
        AddFilter(LogFilter.WithMessageTemplate(template));
        Context.ExpressionBuilder.Append(CultureInfo.InvariantCulture, $".WithMessageTemplate(\"{Lit(template)}\")");
        return Self;
    }

    /// <summary>
    /// Filters to records whose <see cref="FakeLogRecord.Exception"/> is assignable to
    /// <typeparamref name="TException"/>.
    /// </summary>
    /// <typeparam name="TException">The exception type to match.</typeparam>
    /// <returns>This assertion for chaining.</returns>
    public TSelf WithException<TException>() where TException : Exception
    {
        AddFilter(LogFilter.WithException<TException>());
        Context.ExpressionBuilder.Append(CultureInfo.InvariantCulture, $".WithException<{typeof(TException).Name}>()");
        return Self;
    }

    /// <summary>Filters to records whose <see cref="FakeLogRecord.Exception"/> is non-null (any type).</summary>
    /// <returns>This assertion for chaining.</returns>
    public TSelf WithException()
    {
        AddFilter(LogFilter.WithException());
        Context.ExpressionBuilder.Append(".WithException()");
        return Self;
    }

    /// <summary>Filters to records whose <see cref="FakeLogRecord.Exception"/> satisfies <paramref name="predicate"/>.</summary>
    /// <param name="predicate">A predicate over the (non-null) exception. Must be non-null.</param>
    /// <returns>This assertion for chaining.</returns>
    /// <exception cref="ArgumentNullException"><paramref name="predicate"/> is <see langword="null"/>.</exception>
    public TSelf WithException(Func<Exception, bool> predicate)
    {
        AddFilter(LogFilter.WithException(predicate));
        Context.ExpressionBuilder.Append(".WithException(predicate)");
        return Self;
    }

    /// <summary>Filters to records whose <see cref="FakeLogRecord.Exception"/> is <see langword="null"/>.</summary>
    /// <returns>This assertion for chaining.</returns>
    /// <remarks>The complement of <see cref="WithException()"/>. Use when a code path logs at a
    /// warning/error level but deliberately omits the exception object, and the test needs to
    /// assert that no exception was attached.</remarks>
    public TSelf WithoutException()
    {
        AddFilter(LogFilter.WithoutException());
        Context.ExpressionBuilder.Append(".WithoutException()");
        return Self;
    }

    /// <summary>
    /// Filters to records whose <see cref="FakeLogRecord.Exception"/> is non-null and whose
    /// <see cref="Exception.Message"/> contains <paramref name="substring"/> under the supplied
    /// <paramref name="comparison"/>.
    /// </summary>
    /// <param name="substring">The substring to search for in the exception's message. Must be non-null.</param>
    /// <param name="comparison">The string comparison rules. Project convention: pass explicitly.</param>
    /// <returns>This assertion for chaining.</returns>
    /// <exception cref="ArgumentNullException"><paramref name="substring"/> is <see langword="null"/>.</exception>
    public TSelf WithExceptionMessage(string substring, StringComparison comparison)
    {
        AddFilter(LogFilter.WithExceptionMessage(substring, comparison));
        Context.ExpressionBuilder.Append(CultureInfo.InvariantCulture, $".WithExceptionMessage(\"{Lit(substring)}\", {comparison})");
        return Self;
    }

    /// <summary>
    /// Filters to records whose <see cref="FakeLogRecord.Exception"/> wraps an
    /// <see cref="Exception.InnerException"/> assignable to <typeparamref name="TInner"/>. Walks
    /// only one level (does not search deeper inner exceptions). Designed for the gRPC / RPC
    /// pattern where a transport exception (e.g. <c>RpcException</c>) wraps the underlying
    /// domain exception once.
    /// </summary>
    /// <typeparam name="TInner">The inner-exception type to match.</typeparam>
    /// <returns>This assertion for chaining.</returns>
    public TSelf WithInnerException<TInner>() where TInner : Exception
    {
        AddFilter(LogFilter.WithInnerException<TInner>());
        Context.ExpressionBuilder.Append(CultureInfo.InvariantCulture, $".WithInnerException<{typeof(TInner).Name}>()");
        return Self;
    }

    /// <summary>
    /// Filters to records whose <see cref="Exception.InnerException"/>'s
    /// <see cref="Exception.Message"/> contains <paramref name="substring"/> under the supplied
    /// <paramref name="comparison"/>. Walks only one level.
    /// </summary>
    /// <param name="substring">The substring to search for in the inner exception's message. Must be non-null.</param>
    /// <param name="comparison">The string comparison rules. Project convention: pass explicitly.</param>
    /// <returns>This assertion for chaining.</returns>
    /// <exception cref="ArgumentNullException"><paramref name="substring"/> is <see langword="null"/>.</exception>
    public TSelf WithInnerExceptionMessage(string substring, StringComparison comparison)
    {
        AddFilter(LogFilter.WithInnerExceptionMessage(substring, comparison));
        Context.ExpressionBuilder.Append(CultureInfo.InvariantCulture, $".WithInnerExceptionMessage(\"{Lit(substring)}\", {comparison})");
        return Self;
    }

    /// <summary>
    /// Filters to records containing a structured-state entry with the specified
    /// <paramref name="key"/> and <paramref name="value"/> (ordinal string comparison on the
    /// formatted value).
    /// </summary>
    /// <param name="key">The structured-state key. Must be non-null.</param>
    /// <param name="value">The expected string value (ordinal comparison); may be <see langword="null"/>, which also
    /// matches a record that has no entry for <paramref name="key"/>.</param>
    /// <returns>This assertion for chaining.</returns>
    /// <exception cref="ArgumentNullException"><paramref name="key"/> is <see langword="null"/>.</exception>
    public TSelf WithProperty(string key, string? value)
    {
        AddFilter(LogFilter.WithProperty(key, value));
        Context.ExpressionBuilder.Append(CultureInfo.InvariantCulture, $".WithProperty(\"{Lit(key)}\", {(value is null ? "null" : "\"" + Lit(value) + "\"")})");
        return Self;
    }

    /// <summary>
    /// Filters to records containing a structured-state entry with the specified <paramref name="key"/>
    /// whose formatted string value satisfies <paramref name="predicate"/>.
    /// </summary>
    /// <param name="key">The structured-state key. Must be non-null.</param>
    /// <param name="predicate">A predicate applied to the formatted string value. Must be non-null.</param>
    /// <returns>This assertion for chaining.</returns>
    /// <exception cref="ArgumentNullException">A required argument is <see langword="null"/>.</exception>
    public TSelf WithProperty(string key, Func<string?, bool> predicate)
    {
        AddFilter(LogFilter.WithProperty(key, predicate));
        Context.ExpressionBuilder.Append(CultureInfo.InvariantCulture, $".WithProperty(\"{Lit(key)}\", predicate)");
        return Self;
    }

    /// <summary>
    /// Filters to records whose structured-state value at <paramref name="key"/> equals <paramref name="value"/> as the
    /// record stores it: the stored text is the text the record stores for <paramref name="value"/>, or parses back to a
    /// <typeparamref name="T"/> equal to it (compared via <see cref="EqualityComparer{T}.Default"/>).
    /// </summary>
    /// <typeparam name="T">The parsable value type. Must implement <see cref="IParsable{TSelf}"/>.</typeparam>
    /// <param name="key">The structured-state key. Must be non-null.</param>
    /// <param name="value">The expected typed value.</param>
    /// <returns>This assertion for chaining.</returns>
    /// <remarks>FakeLogRecord stores structured-state values as text, with the invariant culture and no format, so a value
    /// matches at the precision the record keeps: a <see cref="DateTimeOffset"/> or <see cref="DateTime"/> without its
    /// fraction of a second (a <see cref="DateTime"/> also without its kind), a <see cref="TimeOnly"/> without seconds.
    /// A failure shows the full value next to the logged text when the two differ:
    /// <c>CanceledAt = 11/30/2026 14:05:06 +00:00 (logged form of 2026-11-30T14:05:06.1230000+00:00)</c>. A value that is
    /// absent never matches. See <see cref="LogFilter.WithProperty{T}(string, T)"/>.</remarks>
    /// <exception cref="ArgumentNullException"><paramref name="key"/> is <see langword="null"/>.</exception>
    public TSelf WithProperty<T>(string key, T value) where T : IParsable<T>
    {
        AddFilter(LogFilter.WithProperty(key, value));
        Context.ExpressionBuilder.Append(CultureInfo.InvariantCulture, $".WithProperty(\"{Lit(key)}\", {Lit(value)})");
        return Self;
    }

    /// <summary>
    /// Filters to records whose structured-state value at <paramref name="key"/> parses to a
    /// <typeparamref name="T"/> satisfying <paramref name="predicate"/>.
    /// </summary>
    /// <typeparam name="T">The parsable value type. Must implement <see cref="IParsable{TSelf}"/>.</typeparam>
    /// <param name="key">The structured-state key. Must be non-null.</param>
    /// <param name="predicate">A predicate over the parsed typed value. Must be non-null.</param>
    /// <returns>This assertion for chaining.</returns>
    /// <remarks>The stored string is parsed back to <typeparamref name="T"/> using
    /// <see cref="CultureInfo.InvariantCulture"/>; a value that is absent or does not parse never matches. The predicate
    /// sees the value at the precision the record keeps: a <see cref="DateTimeOffset"/> or <see cref="DateTime"/> without
    /// its fraction of a second, a <see cref="TimeOnly"/> without seconds.</remarks>
    /// <exception cref="ArgumentNullException">A required argument is <see langword="null"/>.</exception>
    public TSelf WithProperty<T>(string key, Func<T, bool> predicate) where T : IParsable<T>
    {
        AddFilter(LogFilter.WithProperty(key, predicate));
        Context.ExpressionBuilder.Append(CultureInfo.InvariantCulture, $".WithProperty<{typeof(T).Name}>(\"{Lit(key)}\", predicate)");
        return Self;
    }

    /// <summary>
    /// Filters to records emitted while a scope on the calling logger contained a property
    /// with the specified <paramref name="key"/> and <paramref name="value"/> (compared via
    /// <see cref="object.Equals(object?, object?)"/>).
    /// </summary>
    /// <param name="key">The scope-property key. Must be non-null.</param>
    /// <param name="value">The expected scope-property value; may be <see langword="null"/>.</param>
    /// <returns>This assertion for chaining.</returns>
    /// <exception cref="ArgumentNullException"><paramref name="key"/> is <see langword="null"/>.</exception>
    public TSelf WithScopeProperty(string key, object? value)
    {
        AddFilter(LogFilter.WithScopeProperty(key, value));
        Context.ExpressionBuilder.Append(CultureInfo.InvariantCulture, $".WithScopeProperty(\"{Lit(key)}\", {Lit(value ?? "null")})");
        return Self;
    }

    /// <summary>
    /// Filters to records emitted while a scope on the calling logger contained a property with the
    /// specified <paramref name="key"/>, regardless of its value.
    /// </summary>
    /// <param name="key">The scope-property key. Must be non-null.</param>
    /// <returns>This assertion for chaining.</returns>
    /// <remarks>Asserts only that the scope key is present, not its value. Use when the value is set
    /// internally and is not known to the test (for example a caller-info scope). Pairs with
    /// <c>HasNotLogged()</c> to assert a scope key was never attached. A scope property whose value is
    /// <see langword="null"/> still counts as present.</remarks>
    /// <exception cref="ArgumentNullException"><paramref name="key"/> is <see langword="null"/>.</exception>
    public TSelf WithScopeProperty(string key)
    {
        AddFilter(LogFilter.WithScopeProperty(key));
        Context.ExpressionBuilder.Append(CultureInfo.InvariantCulture, $".WithScopeProperty(\"{Lit(key)}\")");
        return Self;
    }

    /// <summary>
    /// Filters to records emitted while a scope on the calling logger contained a property
    /// with the specified <paramref name="key"/> whose value satisfies <paramref name="predicate"/>.
    /// </summary>
    /// <param name="key">The scope-property key. Must be non-null.</param>
    /// <param name="predicate">A predicate applied to the scope-property value. Must be non-null.</param>
    /// <returns>This assertion for chaining.</returns>
    /// <exception cref="ArgumentNullException">A required argument is <see langword="null"/>.</exception>
    public TSelf WithScopeProperty(string key, Func<object?, bool> predicate)
    {
        AddFilter(LogFilter.WithScopeProperty(key, predicate));
        Context.ExpressionBuilder.Append(CultureInfo.InvariantCulture, $".WithScopeProperty(\"{Lit(key)}\", predicate)");
        return Self;
    }

    /// <summary>
    /// Filters to records whose active scopes contain a property at <paramref name="key"/> whose
    /// value is a <typeparamref name="T"/> equal to <paramref name="value"/> (compared via
    /// <see cref="EqualityComparer{T}.Default"/>).
    /// </summary>
    /// <typeparam name="T">The scope-property value type.</typeparam>
    /// <param name="key">The scope-property key. Must be non-null.</param>
    /// <param name="value">The expected typed value.</param>
    /// <returns>This assertion for chaining.</returns>
    /// <remarks>Scope values keep their runtime type, so this compares typed-to-typed and avoids
    /// the boxing-comparison boilerplate of the <see cref="WithScopeProperty(string, object?)"/>
    /// object overload. A scope value of a different runtime type never matches.</remarks>
    /// <exception cref="ArgumentNullException"><paramref name="key"/> is <see langword="null"/>.</exception>
    public TSelf WithScopeProperty<T>(string key, T value)
    {
        AddFilter(LogFilter.WithScopeProperty(key, value));
        Context.ExpressionBuilder.Append(CultureInfo.InvariantCulture, $".WithScopeProperty(\"{Lit(key)}\", {Lit(value)})");
        return Self;
    }

    /// <summary>
    /// Filters to records whose active scopes contain a property at <paramref name="key"/> whose
    /// value is a <typeparamref name="T"/> satisfying <paramref name="predicate"/>.
    /// </summary>
    /// <typeparam name="T">The scope-property value type.</typeparam>
    /// <param name="key">The scope-property key. Must be non-null.</param>
    /// <param name="predicate">A predicate over the typed scope value. Must be non-null.</param>
    /// <returns>This assertion for chaining.</returns>
    /// <remarks>A scope value whose runtime type is not <typeparamref name="T"/> never reaches the predicate.</remarks>
    /// <exception cref="ArgumentNullException">A required argument is <see langword="null"/>.</exception>
    public TSelf WithScopeProperty<T>(string key, Func<T, bool> predicate)
    {
        AddFilter(LogFilter.WithScopeProperty(key, predicate));
        Context.ExpressionBuilder.Append(CultureInfo.InvariantCulture, $".WithScopeProperty<{typeof(T).Name}>(\"{Lit(key)}\", predicate)");
        return Self;
    }

    /// <summary>
    /// Filters to records whose active scopes collectively contain every key/value pair in
    /// <paramref name="required"/> (subset match: each pair must match in some scope; different
    /// pairs may match in different scopes).
    /// </summary>
    /// <param name="required">The required scope-property key/value pairs. Must be non-null.</param>
    /// <returns>This assertion for chaining.</returns>
    /// <exception cref="ArgumentNullException"><paramref name="required"/> is <see langword="null"/>.</exception>
    public TSelf WithScopeProperties(IReadOnlyDictionary<string, object?> required)
    {
        ArgumentNullException.ThrowIfNull(required);
        AddFilter(LogFilter.WithScopeProperties(required));
        Context.ExpressionBuilder.Append(CultureInfo.InvariantCulture, $".WithScopeProperties({{{required.Count} pairs}})");
        return Self;
    }

    /// <summary>
    /// Filters to records emitted by a logger whose category name equals <paramref name="category"/>
    /// (ordinal comparison).
    /// </summary>
    /// <param name="category">The full category name (typically the logger name) to match. Must be non-null.</param>
    /// <returns>This assertion for chaining.</returns>
    /// <exception cref="ArgumentNullException"><paramref name="category"/> is <see langword="null"/>.</exception>
    public TSelf WithCategory(string category)
    {
        AddFilter(LogFilter.WithCategory(category));
        Context.ExpressionBuilder.Append(CultureInfo.InvariantCulture, $".WithCategory(\"{Lit(category)}\")");
        return Self;
    }

    /// <summary>Alias for <see cref="WithCategory(string)"/> using the more colloquial name.</summary>
    /// <param name="loggerName">The full logger name (the category). Must be non-null.</param>
    /// <returns>This assertion for chaining.</returns>
    /// <exception cref="ArgumentNullException"><paramref name="loggerName"/> is <see langword="null"/>.</exception>
    public TSelf WithLoggerName(string loggerName)
    {
        AddFilter(LogFilter.WithCategory(loggerName));
        Context.ExpressionBuilder.Append(CultureInfo.InvariantCulture, $".WithLoggerName(\"{Lit(loggerName)}\")");
        return Self;
    }

    /// <summary>Filters to records whose <see cref="FakeLogRecord.Id"/> ID equals <paramref name="eventId"/>.</summary>
    /// <param name="eventId">The numeric event ID to match.</param>
    /// <returns>This assertion for chaining.</returns>
    public TSelf WithEventId(int eventId)
    {
        AddFilter(LogFilter.WithEventId(eventId));
        Context.ExpressionBuilder.Append(CultureInfo.InvariantCulture, $".WithEventId({eventId})");
        return Self;
    }

    /// <summary>Filters to records whose <see cref="FakeLogRecord.Id"/> ID is any of <paramref name="eventIds"/>.</summary>
    /// <param name="eventIds">The numeric event IDs to match: at least one, duplicates allowed (they match once).</param>
    /// <returns>This assertion for chaining.</returns>
    /// <exception cref="ArgumentNullException"><paramref name="eventIds"/> is <see langword="null"/>.</exception>
    /// <exception cref="ArgumentException"><paramref name="eventIds"/> is empty.</exception>
    public TSelf WithEventIdIn(params int[] eventIds)
    {
        AddFilter(LogFilter.WithEventIdIn(eventIds));
        var ids = string.Join(", ", LogFilter.DistinctInOrder(eventIds).Select(static id => id.ToString(CultureInfo.InvariantCulture)));
        Context.ExpressionBuilder.Append(CultureInfo.InvariantCulture, $".WithEventIdIn({ids})");
        return Self;
    }

    /// <summary>
    /// Filters to records whose <see cref="FakeLogRecord.Id"/> ID is within the inclusive range
    /// <paramref name="min"/>..<paramref name="max"/>.
    /// </summary>
    /// <param name="min">The minimum event ID (inclusive).</param>
    /// <param name="max">The maximum event ID (inclusive).</param>
    /// <returns>This assertion for chaining.</returns>
    /// <exception cref="ArgumentOutOfRangeException"><paramref name="max"/> is less than <paramref name="min"/>.</exception>
    public TSelf WithEventIdInRange(int min, int max)
    {
        AddFilter(LogFilter.WithEventIdInRange(min, max));
        Context.ExpressionBuilder.Append(CultureInfo.InvariantCulture, $".WithEventIdInRange({min}, {max})");
        return Self;
    }

    /// <summary>Filters to records whose <see cref="FakeLogRecord.Id"/> name equals <paramref name="eventName"/> (ordinal).</summary>
    /// <param name="eventName">The event name (the second argument of <see cref="EventId"/>) to match. Must be non-null.</param>
    /// <returns>This assertion for chaining.</returns>
    /// <exception cref="ArgumentNullException"><paramref name="eventName"/> is <see langword="null"/>.</exception>
    public TSelf WithEventName(string eventName)
    {
        AddFilter(LogFilter.WithEventName(eventName));
        Context.ExpressionBuilder.Append(CultureInfo.InvariantCulture, $".WithEventName(\"{Lit(eventName)}\")");
        return Self;
    }

    /// <summary>
    /// Filters to records emitted while a scope of type <typeparamref name="TScope"/> was active
    /// on the calling logger (matched against <see cref="FakeLogRecord.Scopes"/>).
    /// </summary>
    /// <typeparam name="TScope">The scope state type to match.</typeparam>
    /// <returns>This assertion for chaining.</returns>
    public TSelf WithScope<TScope>()
    {
        AddFilter(LogFilter.WithScope<TScope>());
        Context.ExpressionBuilder.Append(CultureInfo.InvariantCulture, $".WithScope<{typeof(TScope).Name}>()");
        return Self;
    }

    /// <summary>
    /// Escape-hatch filter that applies an arbitrary <paramref name="predicate"/> to each record.
    /// Use only when no other filter expresses the constraint cleanly.
    /// </summary>
    /// <param name="predicate">A predicate applied to each <see cref="FakeLogRecord"/>. Must be non-null.</param>
    /// <returns>This assertion for chaining.</returns>
    /// <exception cref="ArgumentNullException"><paramref name="predicate"/> is <see langword="null"/>.</exception>
    public TSelf Where(Func<FakeLogRecord, bool> predicate)
    {
        AddFilter(LogFilter.Where(predicate));
        Context.ExpressionBuilder.Append(".Where(predicate)");
        return Self;
    }

    /// <summary>
    /// Adds a user-supplied <see cref="ILogRecordFilter"/> to the chain. Use this to plug in
    /// composable filter objects built via <see cref="LogFilter"/> factory methods, or
    /// implementations of <see cref="ILogRecordFilter"/> shared across many tests.
    /// </summary>
    /// <param name="filter">The filter. Must be non-null.</param>
    /// <returns>This assertion for chaining.</returns>
    /// <exception cref="ArgumentNullException"><paramref name="filter"/> is <see langword="null"/>.</exception>
    public TSelf WithFilter(ILogRecordFilter filter)
    {
        AddFilter(filter);
        Context.ExpressionBuilder.Append(".WithFilter(...)");
        return Self;
    }

    /// <summary>
    /// Adds a disjunction (OR) of <paramref name="filters"/> as a single composite filter on
    /// the chain. The chain itself is AND-combined; this method composes a sub-disjunction
    /// inside that AND, enabling expressions such as
    /// <c>.AtLevel(Warning).MatchingAny(LogFilter.Containing("a", Ordinal), LogFilter.Containing("b", Ordinal))</c>
    /// = <c>level == Warning AND (msg contains "a" OR msg contains "b")</c>.
    /// </summary>
    /// <param name="filters">The disjunction's children. May be empty (matches no record).</param>
    /// <returns>This assertion for chaining.</returns>
    /// <exception cref="ArgumentNullException"><paramref name="filters"/> is <see langword="null"/>.</exception>
    public TSelf MatchingAny(params ILogRecordFilter[] filters)
    {
        AddFilter(LogFilter.Any(filters));
        Context.ExpressionBuilder.Append(".MatchingAny(...)");
        return Self;
    }

    /// <summary>
    /// Filters to records produced by <em>any</em> of the given definitions. Use it when one logical
    /// event is emitted by more than one definition, for example a verbose form that attaches the
    /// exception and a terse form that folds the exception text into the message, selected at run
    /// time by a flag:
    /// <c>.HasLogged().MatchingAny(PingFailed, PingFailedWithException).AtLeast(1)</c>.
    /// </summary>
    /// <param name="definition">The first definition. Must be non-null.</param>
    /// <param name="moreDefinitions">Any further definitions. Must be non-null and contain no nulls.</param>
    /// <returns>This assertion for chaining.</returns>
    /// <remarks>
    /// <para>There is deliberately no "matching all definitions" counterpart: a record carries exactly
    /// one identity, so requiring it to match two distinct definitions can never be satisfied. To
    /// narrow a single definition further, chain the level, property, and exception filters after
    /// <see cref="Matching(LogDefinition)"/>.</para>
    /// <para>The first definition is a separate parameter so that a bare <c>MatchingAny()</c> keeps
    /// resolving to the <see cref="MatchingAny(ILogRecordFilter[])"/> overload rather than becoming
    /// ambiguous between the two.</para>
    /// </remarks>
    /// <exception cref="ArgumentNullException">A required argument is <see langword="null"/>.</exception>
    public TSelf MatchingAny(LogDefinition definition, params LogDefinition[] moreDefinitions)
    {
        ArgumentNullException.ThrowIfNull(moreDefinitions);
        AddFilter(LogFilter.MatchingAny(definition, moreDefinitions));
        Context.ExpressionBuilder.Append(CultureInfo.InvariantCulture, $".MatchingAny({moreDefinitions.Length + 1} definitions)");
        return Self;
    }

    /// <summary>
    /// Adds a conjunction (AND) of <paramref name="filters"/> as a single composite filter
    /// on the chain. Equivalent to chaining the filters individually but useful when composing
    /// pre-built reusable filters.
    /// </summary>
    /// <param name="filters">The conjunction's children. May be empty (matches every record).</param>
    /// <returns>This assertion for chaining.</returns>
    /// <exception cref="ArgumentNullException"><paramref name="filters"/> is <see langword="null"/>.</exception>
    public TSelf MatchingAll(params ILogRecordFilter[] filters)
    {
        AddFilter(LogFilter.All(filters));
        Context.ExpressionBuilder.Append(".MatchingAll(...)");
        return Self;
    }

    /// <summary>
    /// Adds the negation of <paramref name="filter"/> to the chain. A record matches when the
    /// inner filter does <em>not</em>.
    /// </summary>
    /// <param name="filter">The filter to negate. Must be non-null.</param>
    /// <returns>This assertion for chaining.</returns>
    /// <exception cref="ArgumentNullException"><paramref name="filter"/> is <see langword="null"/>.</exception>
    public TSelf Not(ILogRecordFilter filter)
    {
        AddFilter(LogFilter.Not(filter));
        Context.ExpressionBuilder.Append(".Not(...)");
        return Self;
    }

    /// <summary>Filters to records whose message does not contain <paramref name="substring"/>.</summary>
    /// <param name="substring">The substring that must not appear. Must be non-null.</param>
    /// <param name="comparison">The string comparison.</param>
    /// <returns>This assertion for chaining.</returns>
    /// <exception cref="ArgumentNullException"><paramref name="substring"/> is <see langword="null"/>.</exception>
    public TSelf NotContaining(string substring, StringComparison comparison)
    {
        AddFilter(LogFilter.Not(LogFilter.Containing(substring, comparison)));
        Context.ExpressionBuilder.Append(CultureInfo.InvariantCulture, $".NotContaining(\"{Lit(substring)}\", {comparison})");
        return Self;
    }

    /// <summary>Filters to records whose level is not <paramref name="level"/>.</summary>
    /// <param name="level">The log level to exclude.</param>
    /// <returns>This assertion for chaining.</returns>
    public TSelf NotAtLevel(LogLevel level)
    {
        AddFilter(LogFilter.Not(LogFilter.AtLevel(level)));
        _matchableLevels.Remove(level);
        Context.ExpressionBuilder.Append(CultureInfo.InvariantCulture, $".NotAtLevel({level})");
        return Self;
    }

    /// <summary>Filters to records whose category is not <paramref name="category"/>.</summary>
    /// <param name="category">The category name to exclude. Must be non-null.</param>
    /// <returns>This assertion for chaining.</returns>
    /// <exception cref="ArgumentNullException"><paramref name="category"/> is <see langword="null"/>.</exception>
    public TSelf ExcludingCategory(string category)
    {
        AddFilter(LogFilter.Not(LogFilter.WithCategory(category)));
        Context.ExpressionBuilder.Append(CultureInfo.InvariantCulture, $".ExcludingCategory(\"{Lit(category)}\")");
        return Self;
    }

    /// <summary>Filters to records whose level is not <paramref name="level"/> (alias for <see cref="NotAtLevel"/>).</summary>
    /// <param name="level">The log level to exclude.</param>
    /// <returns>This assertion for chaining.</returns>
    public TSelf ExcludingLevel(LogLevel level) => NotAtLevel(level);

    /// <summary>
    /// Conditionally applies <paramref name="apply"/> to this assertion. When
    /// <paramref name="condition"/> is <see langword="true"/>, runs the configurator and
    /// returns this for chaining; when <see langword="false"/>, returns this unchanged.
    /// Useful in parameterized tests to avoid branching the entire assertion chain on a
    /// boolean: <c>.HasLogged().AtLevel(Warning).When(expectRetry, b =&gt; b.Containing("retry", Ordinal)).AtLeast(1)</c>.
    /// </summary>
    /// <param name="condition">When <see langword="true"/>, applies the configurator.</param>
    /// <param name="apply">The configurator. Must be non-null.</param>
    /// <returns>This assertion for chaining.</returns>
    /// <exception cref="ArgumentNullException"><paramref name="apply"/> is <see langword="null"/>.</exception>
    public TSelf When(bool condition, Action<TSelf> apply)
    {
        ArgumentNullException.ThrowIfNull(apply);
        if (condition)
            apply(Self);
        Context.ExpressionBuilder.Append(CultureInfo.InvariantCulture, $".When({condition}, ...)");
        return Self;
    }

    /// <summary>
    /// Same as <see cref="When(bool, Action{TSelf})"/>, for configurators written as expression
    /// lambdas such as <c>b =&gt; b.Containing("retry", StringComparison.Ordinal)</c>. Such a lambda
    /// returns the assertion, which is awaitable; passed as an <see cref="Action{T}"/> that value
    /// would be discarded, which analyzers that require awaitables to be observed report
    /// (Meziantou MA0134, Microsoft.VisualStudio.Threading VSTHRD110). C# overload resolution picks
    /// this overload for expression lambdas; statement lambdas keep binding to the
    /// <see cref="Action{T}"/> overload.
    /// </summary>
    /// <param name="condition">When <see langword="true"/>, applies the configurator.</param>
    /// <param name="apply">The configurator. Must be non-null.</param>
    /// <returns>This assertion for chaining.</returns>
    /// <exception cref="ArgumentNullException"><paramref name="apply"/> is <see langword="null"/>.</exception>
    public TSelf When(bool condition, Func<TSelf, TSelf> apply)
    {
        ArgumentNullException.ThrowIfNull(apply);
        return When(condition, assertion => { _ = apply(assertion); });
    }

    /// <summary>Counts records in <paramref name="snapshot"/> that satisfy every filter in the chain.</summary>
    /// <param name="snapshot">The captured records to evaluate.</param>
    /// <returns>The number of matching records.</returns>
    /// <exception cref="ArgumentNullException"><paramref name="snapshot"/> is <see langword="null"/>.</exception>
    protected int CountMatches(IReadOnlyList<FakeLogRecord> snapshot)
    {
        ArgumentNullException.ThrowIfNull(snapshot);
        return snapshot.Count(r => _filters.Count is 0 || _filters.TrueForAll(f => f.Matches(r)));
    }

    /// <summary>
    /// Returns the matching records from <paramref name="snapshot"/> as a snapshot list (a defensive
    /// copy not bound to the live collector).
    /// </summary>
    /// <param name="snapshot">The captured records to evaluate.</param>
    /// <returns>The matched records in original order.</returns>
    /// <exception cref="ArgumentNullException"><paramref name="snapshot"/> is <see langword="null"/>.</exception>
    protected IReadOnlyList<FakeLogRecord> GetMatches(IReadOnlyList<FakeLogRecord> snapshot)
    {
        ArgumentNullException.ThrowIfNull(snapshot);
        return [.. snapshot.Where(r => _filters.Count is 0 || _filters.TrueForAll(f => f.Matches(r)))];
    }

    /// <summary>
    /// Appends the human-readable filter chain (e.g. <c> matching: Level = Warning, Message contains "x" (Ordinal)</c>)
    /// to <paramref name="sb"/>. Emits nothing if no filters have been added.
    /// </summary>
    /// <param name="sb">The target string builder for the expectation message.</param>
    /// <exception cref="ArgumentNullException"><paramref name="sb"/> is <see langword="null"/>.</exception>
    protected void AppendFilterSummary(StringBuilder sb)
    {
        ArgumentNullException.ThrowIfNull(sb);
        if (_filters.Count > 0)
        {
            sb.Append(" matching: ")
                .AppendJoin(", ", _filters.Select(static f => LogAssertionRendering.Describe(f)));
        }
    }

    /// <summary>
    /// Renders the matching summary plus the captured records (level, category, message, structured properties,
    /// scopes, exception) for use in failure messages: the last 50, after a line that counts the earlier ones.
    /// </summary>
    /// <param name="matchCount">The number of matching records.</param>
    /// <param name="snapshot">All captured records.</param>
    /// <returns>The multi-line failure message body.</returns>
    /// <exception cref="ArgumentNullException"><paramref name="snapshot"/> is <see langword="null"/>.</exception>
    protected static string BuildFailureMessage(int matchCount, IReadOnlyList<FakeLogRecord> snapshot)
    {
        ArgumentNullException.ThrowIfNull(snapshot);
        return LogAssertionRendering.WithCapturedRecords(
            string.Create(CultureInfo.InvariantCulture, $"{matchCount} record(s) matched"), snapshot);
    }

    /// <summary>
    /// Appends the captured-records section of a failure message to <paramref name="sb"/>, in the format of
    /// <c>LogAssertionRendering.AppendCapturedRecords</c> (and so of <c>FakeLogCollector.DumpTo(...)</c>), but only the
    /// last 50 records, after one line <c>(N earlier record(s) not shown)</c> when there are more. Explicit dumps
    /// write every record.
    /// </summary>
    /// <param name="sb">The target string builder.</param>
    /// <param name="snapshot">All captured records.</param>
    /// <exception cref="ArgumentNullException">A required argument is <see langword="null"/>.</exception>
    protected static void AppendCapturedRecords(StringBuilder sb, IReadOnlyList<FakeLogRecord> snapshot)
    {
        ArgumentNullException.ThrowIfNull(sb);
        ArgumentNullException.ThrowIfNull(snapshot);
        LogAssertionRendering.AppendFailureRecords(sb, snapshot);
    }
}
