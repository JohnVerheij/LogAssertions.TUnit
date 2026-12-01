using System;
using System.Collections.Generic;
using System.Globalization;
using System.Threading;
using System.Threading.Tasks;
using LogAssertions;
using Microsoft.Extensions.Logging;
using Microsoft.Extensions.Logging.Testing;

namespace LogAssertions.Tests;

/// <summary>
/// Pins <see cref="LogFilter.ContainingAnywhere"/> (v0.18.0): the substring is found in the formatted message, a property
/// value, a scope of any shape, a value that is a collection, and an exception message of the whole exception chain, with
/// invariant-culture text, and nowhere else; and the locations a failure names.
/// </summary>
[Timeout(10_000)]
[NotInParallel(nameof(CultureInfo))]
internal sealed class ContainingAnywhereTests
{
    /// <summary>The substring the tests look for.</summary>
    private const string Secret = "S3cr3t";

    /// <summary>A scope with one value, created from a message template.</summary>
    private static readonly Func<ILogger, string, IDisposable?> CallerScope = LoggerMessage.DefineScope<string>("Caller {Token}");

    /// <summary>A scope with an array value, created from a message template.</summary>
    private static readonly Func<ILogger, string[], IDisposable?> TokensScope = LoggerMessage.DefineScope<string[]>("Tokens {Tokens}");

    /// <summary>A scope with a decimal value, created from a message template.</summary>
    private static readonly Func<ILogger, decimal, IDisposable?> AmountScope = LoggerMessage.DefineScope<decimal>("Amount {Amount}");

    /// <summary>A scope created from a message template with no placeholder: a key/value scope without values.</summary>
    private static readonly Func<ILogger, IDisposable?> PlainScope = LoggerMessage.DefineScope("plain scope " + Secret);

    /// <summary>A scope whose template names the substring, and whose value does not hold it.</summary>
    private static readonly Func<ILogger, string, IDisposable?> NamedScope = LoggerMessage.DefineScope<string>("Scope {" + Secret + "}");

    /// <summary>A state that is not a key/value list.</summary>
    private static readonly object CustomState = new();

    /// <summary>Logs through <paramref name="write"/> and returns the record.</summary>
    /// <param name="write">Writes exactly one record.</param>
    /// <returns>The record.</returns>
    private static FakeLogRecord Record(Action<ILogger> write)
    {
        FakeLogCollector collector = new();
        write(new FakeLogger(collector, "Category"));
        return collector.LatestRecord;
    }

    /// <summary>Returns whether the record <paramref name="write"/> logs carries <paramref name="substring"/>
    /// anywhere.</summary>
    /// <param name="write">Writes exactly one record.</param>
    /// <param name="substring">The substring.</param>
    /// <param name="comparison">The string comparison.</param>
    /// <returns>Whether the filter matched the record.</returns>
    private static bool Finds(Action<ILogger> write, string substring = Secret, StringComparison comparison = StringComparison.Ordinal)
        => LogFilter.ContainingAnywhere(substring, comparison).Matches(Record(write));

    /// <summary>Returns where the record <paramref name="write"/> logs carries <see cref="Secret"/>.</summary>
    /// <param name="write">Writes exactly one record.</param>
    /// <returns>The locations, comma-separated.</returns>
    private static string Where(Action<ILogger> write) => string.Join(", ", RecordText.Locate(Record(write), Secret, StringComparison.Ordinal));

    /// <summary>Logs a record whose message is <paramref name="message"/> and whose state is
    /// <paramref name="state"/>.</summary>
    /// <param name="logger">The logger.</param>
    /// <param name="message">The formatted message.</param>
    /// <param name="state">The key/value state.</param>
    /// <param name="exception">The exception, if any.</param>
    private static void Write(ILogger logger, string message, IReadOnlyList<KeyValuePair<string, object?>> state, Exception? exception = null)
        => logger.Log(LogLevel.Information, new EventId(1, "Event"), state, exception, (_, _) => message);

    /// <summary>Logs a record with neither the substring in its message nor properties, inside whatever scopes are
    /// open.</summary>
    /// <param name="logger">The logger.</param>
    private static void Plain(ILogger logger) => Write(logger, "nothing here", []);

    /// <summary>The substring is found in the message and in a property value the template does not use.</summary>
    [Test]
    public async Task FindsTheSubstringInMessageAndProperties(CancellationToken cancellationToken)
    {
        cancellationToken.ThrowIfCancellationRequested();

        await Assert.That(Finds(static log => Write(log, "token " + Secret, []))).IsTrue();
        await Assert.That(Finds(static log => Write(log, "nothing here", [new("Token", Secret), new("Empty", null)]))).IsTrue();
        await Assert.That(Finds(static log => Write(log, "nothing here", [new("Tokens", new[] { "a", Secret })]))).IsTrue();
    }

    /// <summary>The substring is found in a scope of every shape: key/value scopes with object or string values (a
    /// dictionary, a list of pairs, a template scope), a value that is a collection, an enumerable scope, and a scope known
    /// only by its text (a string, a tuple, a pair, a type that overrides <c>ToString()</c>).</summary>
    [Test]
    public async Task FindsTheSubstringInEveryScopeShape(CancellationToken cancellationToken)
    {
        cancellationToken.ThrowIfCancellationRequested();
        object[] scopes =
        [
            new Dictionary<string, object?>(StringComparer.Ordinal) { ["Empty"] = null, ["Token"] = Secret },
            new Dictionary<string, string>(StringComparer.Ordinal) { ["Token"] = Secret },
            new List<KeyValuePair<string, string>> { new("Token", Secret) },
            new Dictionary<string, object>(StringComparer.Ordinal) { ["Tokens"] = new[] { "a", Secret } },
            new[] { Secret },
            new List<object> { 1, new[] { Secret } },
            "text scope " + Secret,
            ("Token", Secret),
            new KeyValuePair<string, object>("Token", Secret),
            new TextScope(),
        ];

        foreach (var scope in scopes)
        {
            await Assert.That(Finds(log =>
            {
                using (log.BeginScope(scope))
                    Plain(log);
            })).IsTrue();
        }

        await Assert.That(Finds(static log =>
        {
            using (CallerScope(log, Secret))
                Plain(log);
        })).IsTrue();
        await Assert.That(Finds(static log =>
        {
            using (TokensScope(log, ["a", Secret]))
                Plain(log);
        })).IsTrue();
        await Assert.That(Finds(static log =>
        {
            using (PlainScope(log))
                Plain(log);
        })).IsTrue();
    }

    /// <summary>A scope known only by its type name is not searched (its default <c>ToString()</c> would otherwise match
    /// the type name), a collection that holds itself ends the search, and a value nested deeper than three collections
    /// is not searched.</summary>
    [Test]
    public async Task OpaqueCyclicAndDeepValues(CancellationToken cancellationToken)
    {
        cancellationToken.ThrowIfCancellationRequested();
        List<object> cyclic = ["a"];
        cyclic.Add(cyclic);
        object[] deep = [new object[] { new object[] { new object[] { Secret } } }];
        object[] shallow = [new object[] { new object[] { Secret } }];

        await Assert.That(Finds(static log =>
        {
            using (log.BeginScope(new OpaqueScope()))
                Plain(log);
        }, nameof(OpaqueScope))).IsFalse();
        await Assert.That(Finds(static log =>
        {
            using (log.BeginScope(new Dictionary<string, string>(StringComparer.Ordinal) { ["k"] = "v" }))
                Plain(log);
        }, "String")).IsFalse();
        await Assert.That(Finds(log =>
        {
            using (log.BeginScope(new Dictionary<string, object>(StringComparer.Ordinal) { ["Cycle"] = cyclic }))
                Plain(log);
        })).IsFalse();
        await Assert.That(Finds(log =>
        {
            using (log.BeginScope(new Dictionary<string, object>(StringComparer.Ordinal) { ["Deep"] = deep }))
                Plain(log);
        })).IsFalse();
        await Assert.That(Finds(log =>
        {
            using (log.BeginScope(new Dictionary<string, object>(StringComparer.Ordinal) { ["Shallow"] = shallow }))
                Plain(log);
        })).IsTrue();
    }

    /// <summary>Scope values are searched in their invariant-culture text, as a record stores a property, whatever the
    /// current culture.</summary>
    [Test]
    public async Task SearchesScopeValuesWithTheInvariantCulture(CancellationToken cancellationToken)
    {
        cancellationToken.ThrowIfCancellationRequested();
        var previous = CultureInfo.CurrentCulture;
        CultureInfo.CurrentCulture = new CultureInfo("nl-NL");
        try
        {
            await Assert.That(Finds(static log =>
            {
                using (log.BeginScope(new Dictionary<string, object>(StringComparer.Ordinal) { ["Amount"] = 1234.5m }))
                    Plain(log);
            }, "1234.5")).IsTrue();
            await Assert.That(Finds(static log =>
            {
                using (AmountScope(log, 1234.5m))
                    Plain(log);
            }, "1234.5")).IsTrue();
            await Assert.That(Finds(static log =>
            {
                using (log.BeginScope<object>(1234.5m))
                    Plain(log);
            }, "1234,5")).IsFalse();
        }
        finally
        {
            CultureInfo.CurrentCulture = previous;
        }
    }

    /// <summary>A hit in the first of two scopes ends the search; a capture that opens a scope still captures the
    /// call.</summary>
    [Test]
    public async Task FirstScopeHit_EndsTheSearch(CancellationToken cancellationToken)
    {
        cancellationToken.ThrowIfCancellationRequested();

        await Assert.That(Finds(static log =>
        {
            using (log.BeginScope("first " + Secret))
            using (log.BeginScope("second"))
                Plain(log);
        })).IsTrue();
        var definition = LogDefinition.Capture(static log =>
        {
            using (log.BeginScope("scope"))
                Plain(log);
        });
        await Assert.That(definition.Id.Name).IsEqualTo("Event");
    }

    /// <summary>The substring is found in the message of the record's exception, of an inner exception, and of any inner
    /// exception of an <see cref="AggregateException"/>, also one level further down.</summary>
    [Test]
    public async Task FindsTheSubstringInTheExceptionChain(CancellationToken cancellationToken)
    {
        cancellationToken.ThrowIfCancellationRequested();

        await Assert.That(Finds(static log => Write(log, "failed", [], new InvalidOperationException("bad " + Secret)))).IsTrue();
        await Assert.That(Finds(static log => Write(log, "failed", [], new InvalidOperationException("outer", new FormatException("inner " + Secret))))).IsTrue();
        await Assert.That(Finds(static log => Write(log, "failed", [], new AggregateException(
            new InvalidOperationException("first"), new FormatException("second " + Secret))))).IsTrue();
        await Assert.That(Finds(static log => Write(log, "failed", [], new AggregateException(
            "agg", new InvalidOperationException("o", new FormatException(Secret)))))).IsTrue();
        await Assert.That(Finds(static log => Write(log, "failed", [], new AggregateException(
            new InvalidOperationException("first"), new FormatException("second"))))).IsFalse();
        await Assert.That(Finds(static log => Write(log, "failed", [], new InvalidOperationException("outer", new FormatException("inner"))))).IsFalse();
    }

    /// <summary>Keys, templates, the category, the event name, a scope's template, and a record whose state is not a
    /// key/value list are not searched beyond the message.</summary>
    [Test]
    public async Task DoesNotSearchKeysTemplatesOrNames(CancellationToken cancellationToken)
    {
        cancellationToken.ThrowIfCancellationRequested();

        await Assert.That(Finds(static log => Write(log, "nothing here", [new(Secret, "value"), new("{OriginalFormat}", "Template {" + Secret + "}")]))).IsFalse();
        await Assert.That(Finds(static log =>
        {
            using (NamedScope(log, "value"))
            using (log.BeginScope<object>(null!))
                Plain(log);
        })).IsFalse();
        await Assert.That(Finds(static log => log.Log(LogLevel.Information, new EventId(2, Secret), CustomState, null, static (_, _) => "custom state"))).IsFalse();

        FakeLogCollector collector = new();
        Write(new FakeLogger(collector, Secret), "nothing here", []);
        await Assert.That(LogFilter.ContainingAnywhere(Secret, StringComparison.Ordinal).Matches(collector.LatestRecord)).IsFalse();
    }

    /// <summary>The locations a failure names: each place once, in the order of the search, with the key, the scope
    /// kind, or the exception's type and depth.</summary>
    [Test]
    public async Task LocateNamesEachPlace(CancellationToken cancellationToken)
    {
        cancellationToken.ThrowIfCancellationRequested();

        await Assert.That(Where(static log =>
        {
            using (log.BeginScope(new Dictionary<string, object>(StringComparer.Ordinal) { ["Token"] = Secret, ["Again"] = Secret }))
            using (log.BeginScope(new[] { Secret }))
            using (log.BeginScope("text " + Secret))
            using (CallerScope(log, Secret))
                Write(log, "msg " + Secret, [new("Password", Secret), new("Other", "x")], new InvalidOperationException(
                    Secret, new AggregateException(new FormatException("x"), new InvalidOperationException("y", new FormatException(Secret)))));
        })).IsEqualTo(
            "message, property Password, scope value Token, scope value Again, scope item, scope, exception InvalidOperationException, "
            + "exception FormatException (inner, depth 3)");
        await Assert.That(Where(Plain)).IsEqualTo(string.Empty);
    }

    /// <summary>The comparison applies, and the description says where the filter searched.</summary>
    [Test]
    public async Task HonorsTheComparisonAndDescribesTheSearch(CancellationToken cancellationToken)
    {
        cancellationToken.ThrowIfCancellationRequested();

        await Assert.That(Finds(static log => Write(log, "nothing here", [new("Token", Secret.ToUpperInvariant())]))).IsFalse();
        await Assert.That(Finds(static log => Write(log, "nothing here", [new("Token", Secret.ToUpperInvariant())]), Secret, StringComparison.OrdinalIgnoreCase)).IsTrue();
        await Assert.That(LogFilter.ContainingAnywhere("x", StringComparison.OrdinalIgnoreCase).Description)
            .IsEqualTo("Message, property values, scopes or exception messages contain \"x\" (OrdinalIgnoreCase)");
        await Assert.That(() => LogFilter.ContainingAnywhere(null!, StringComparison.Ordinal)).Throws<ArgumentNullException>();
    }

    /// <summary>A scope that is not a key/value list, found by its text.</summary>
    private sealed class TextScope
    {
        /// <inheritdoc/>
        public override string ToString() => "text scope " + Secret;
    }

    /// <summary>A scope whose <c>ToString()</c> is only its type name.</summary>
    private sealed class OpaqueScope
    {
        /// <summary>A value the scope carries, which its text does not show.</summary>
        public int Value { get; } = 7;
    }
}
