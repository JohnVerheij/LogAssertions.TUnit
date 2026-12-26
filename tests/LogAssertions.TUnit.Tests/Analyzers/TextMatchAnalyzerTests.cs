using System;
using System.Globalization;
using System.Linq;
using System.Threading;
using System.Threading.Tasks;
using LogAssertions.Generator;
using Microsoft.CodeAnalysis;

namespace LogAssertions.TUnit.Tests.Analyzers;

/// <summary>Tests for <see cref="TextMatchAnalyzer"/>: which text checks <c>LOGA007</c> reports, which it leaves alone, and
/// what its message names. How the rest of a check counts, and <c>LOGA008</c>, are in
/// <see cref="TextMatchWholeCheckTests"/>.</summary>
[Category("Analyzer")]
[Timeout(120_000)]
internal sealed class TextMatchAnalyzerTests
{
    /// <summary>The product the snippets test: log methods that share texts in different numbers and at different
    /// levels, an escaped brace with a placeholder and without one, two placeholders that touch and one that is not closed,
    /// the name of a method in the text, a method without a message, a private one, and two that share a name.</summary>
    internal const string ShopSource = """
        using Microsoft.Extensions.Logging;

        [assembly: System.Runtime.CompilerServices.InternalsVisibleTo("Snippet")]

        namespace Shop
        {
            internal static class OrderLog
            {
                [LoggerMessage(EventId = 1, Level = LogLevel.Information, Message = "Order {OrderId} shipped to {City}")]
                internal static void Shipped(ILogger logger, int orderId, string city) { }

                [LoggerMessage(EventId = 2, Level = LogLevel.Information, Message = "Order {OrderId} packed {{by hand}}")]
                internal static void Packed(ILogger logger, int orderId) { }

                [LoggerMessage(EventId = 3, Level = LogLevel.Warning, Message = "Payment of order {OrderId} declined")]
                internal static void Declined(ILogger logger, int orderId) { }

                [LoggerMessage(EventId = 4, Level = LogLevel.Error, Message = "Payment service declined the connection")]
                internal static void Unreachable(ILogger logger) { }

                [LoggerMessage(EventId = 5, Level = LogLevel.Information, Message = "Payment received")]
                internal static void Received(ILogger logger) { }

                [LoggerMessage(EventId = 6, Message = "Stock level {Level} reached")]
                internal static void Stock(ILogger logger, LogLevel level) { }

                [LoggerMessage(EventId = 7, Level = LogLevel.Information)]
                internal static void Silent(ILogger logger) { }

                [LoggerMessage(EventId = 8, Level = LogLevel.Information, Message = "Vault opened")]
                private static void Opened(ILogger logger) { }

                [LoggerMessage(EventId = 9, Level = LogLevel.Information, Message = "Twice named, once")]
                internal static void Twice(ILogger logger) { }

                [LoggerMessage(EventId = 10, Level = LogLevel.Information, Message = "Twice named, again {Count}")]
                internal static void Twice(ILogger logger, int count) { }

                [LoggerMessage(EventId = 11, Level = LogLevel.Warning, Message = "GetStatus failed at the start")]
                internal static void StatusFailed(ILogger logger) { }

                [LoggerMessage(EventId = 12, Level = LogLevel.Information, Message = "Lane {From}{To} joined {unclosed")]
                internal static void Joined(ILogger logger, int from, int to) { }

                [LoggerMessage(EventId = 13, Level = LogLevel.Information, Message = "Gate {{north}} closed")]
                internal static void Closed(ILogger logger) { }
            }
        }
        """;

    /// <summary>The opt-in of the product.</summary>
    internal const string OptIn = "[assembly: GenerateLogDefinitions(typeof(Shop.OrderLog))]\n";

    /// <summary>The product as metadata.</summary>
    private static readonly Lazy<MetadataReference[]> ShopReference = new(static () => [AnalyzerHarness.Assembly("Shop", ShopSource)]);

    /// <summary>The product the snippets test.</summary>
    internal static MetadataReference[] Shop => ShopReference.Value;

    /// <summary>What the message adds when it names two definitions.</summary>
    private const string Choice = "; use Matching when the test means only one of them";

    /// <summary>Wraps statements in a test-like method with a collector, a text and a count that are not constants.</summary>
    /// <param name="statements">The statements.</param>
    /// <returns>The source.</returns>
    internal static string InMethod(string statements) => OptIn + $$"""
        public class Checks
        {
            private const string Shipped = "shipped to";

            public async Task Check(FakeLogCollector collector, string text, int count, StringComparison comparison, LogLevel level)
            {
                {{statements}}
            }
        }
        """;

    /// <summary>A text check that needs a match is reported when one or two visible templates have the text.</summary>
    /// <param name="statement">The marked statement.</param>
    /// <param name="definitions">The definitions the message names.</param>
    /// <param name="cancellationToken">The test's token.</param>
    [Test]
    [Arguments("await Assert.That(collector).HasLogged().{|LOGA007:Containing(\"shipped to\", StringComparison.Ordinal)|};", "Matching(OrderLogLogDefinitions.Shipped)")]
    [Arguments("await Assert.That(collector).HasLogged().{|LOGA007:Containing(\"SHIPPED\", StringComparison.OrdinalIgnoreCase)|}.Once();", "Matching(OrderLogLogDefinitions.Shipped)")]
    [Arguments("await Assert.That(collector).HasLogged().{|LOGA007:Containing(comparison: StringComparison.Ordinal, substring: Shipped)|}.AtLeast(1);", "Matching(OrderLogLogDefinitions.Shipped)")]
    [Arguments("await Assert.That(collector).HasLogged().{|LOGA007:Containing(\"packed {by hand}\", StringComparison.Ordinal)|}.Exactly(2);", "Matching(OrderLogLogDefinitions.Packed)")]
    [Arguments("await Assert.That(collector).HasLogged().{|LOGA007:Containing(\"declined\", StringComparison.Ordinal)|}.Between(1, 2);", "MatchingAny(OrderLogLogDefinitions.Declined, OrderLogLogDefinitions.Unreachable)")]
    [Arguments("await Assert.That(collector).HasLogged().{|LOGA007:Containing(\"Order \", StringComparison.Ordinal)|};", "MatchingAny(OrderLogLogDefinitions.Packed, OrderLogLogDefinitions.Shipped)")]
    [Arguments("await Assert.That(collector).HasLoggedOnce().{|LOGA007:Containing(\"shipped\", StringComparison.Ordinal)|};", "Matching(OrderLogLogDefinitions.Shipped)")]
    [Arguments("await Assert.That(collector).HasLoggedExactly(2).{|LOGA007:Containing(\"shipped\", StringComparison.Ordinal)|};", "Matching(OrderLogLogDefinitions.Shipped)")]
    [Arguments("await Assert.That(collector).HasLoggedBetween(1, count).{|LOGA007:Containing(\"shipped\", StringComparison.Ordinal)|};", "Matching(OrderLogLogDefinitions.Shipped)")]
    [Arguments("await Assert.That(collector).HasLoggedAtLeast(2).{|LOGA007:Containing(\"shipped\", StringComparison.Ordinal)|};", "Matching(OrderLogLogDefinitions.Shipped)")]
    [Arguments("await Assert.That(collector).HasLogged().{|LOGA007:ContainingAll(StringComparison.Ordinal, \"Payment\", \"declined\", \"connection\")|};", "Matching(OrderLogLogDefinitions.Unreachable)")]
    [Arguments("await Assert.That(collector).HasLogged().{|LOGA007:ContainingAny(StringComparison.Ordinal, \"shipped\", \"packed\")|};", "MatchingAny(OrderLogLogDefinitions.Packed, OrderLogLogDefinitions.Shipped)")]
    [Arguments("await Assert.That(collector).HasLogged().{|LOGA007:ContainingAll(StringComparison.Ordinal, [\"service\", \"connection\"])|};", "Matching(OrderLogLogDefinitions.Unreachable)")]
    [Arguments("await Assert.That(collector).HasLogged().{|LOGA007:ContainingAny(StringComparison.Ordinal, [\"service\", \"connection\"])|};", "Matching(OrderLogLogDefinitions.Unreachable)")]
    [Arguments("await Assert.That(collector).WillLog(TimeSpan.FromSeconds(1)).{|LOGA007:Containing(\"shipped\", StringComparison.Ordinal)|};", "Matching(OrderLogLogDefinitions.Shipped)")]
    [Arguments("await Assert.That(collector).HasLogged().{|LOGA007:Containing(\"shipped\", StringComparison.Ordinal)|}.WithProperty(\"OrderId\", 42).Because(\"it ships\");", "Matching(OrderLogLogDefinitions.Shipped)")]
    [Arguments("var record = await Assert.That(collector).HasLogged().{|LOGA007:Containing(\"shipped\", StringComparison.Ordinal)|}.Once().GetMatch().ConfigureAwait(false);", "Matching(OrderLogLogDefinitions.Shipped)")]
    [Arguments("var record = Assert.That(collector).HasLogged().{|LOGA007:Containing(\"shipped\", StringComparison.Ordinal)|}.GetMatch().Result;", "Matching(OrderLogLogDefinitions.Shipped)")]
    [Arguments("await Assert.That(collector).HasLogged().{|LOGA007:Containing(\"shipped\", StringComparison.Ordinal)|}.And.HasNotLogged().Containing(\"declined\", StringComparison.Ordinal);", "Matching(OrderLogLogDefinitions.Shipped)")]
    [Arguments("await Assert.That(collector).AssertAllAsync(c => c.HasLogged().{|LOGA007:Containing(\"shipped\", StringComparison.Ordinal)|}, c => c.HasNotLogged().AtLevel(LogLevel.Error));", "Matching(OrderLogLogDefinitions.Shipped)")]
    [Arguments("await Assert.That(collector).AssertAllAsync(c => { return c.HasLogged().{|LOGA007:Containing(\"shipped\", StringComparison.Ordinal)|}; });", "Matching(OrderLogLogDefinitions.Shipped)")]
    [Arguments("Func<Task> check = async () => await Assert.That(collector).HasLogged().{|LOGA007:Containing(\"shipped\", StringComparison.Ordinal)|}; await check();", "Matching(OrderLogLogDefinitions.Shipped)")]
    [Arguments("await Assert.That(collector).HasLogged().Matching(new System.Text.RegularExpressions.Regex(\"4.\")).{|LOGA007:Containing(\"shipped\", StringComparison.Ordinal)|};", "Matching(OrderLogLogDefinitions.Shipped)")]
    [Arguments("await Assert.That(collector).HasLogged().{|LOGA007:Containing(\"GetStatus failed\", StringComparison.Ordinal)|};", "Matching(OrderLogLogDefinitions.StatusFailed)")]
    [Arguments("await Assert.That(collector).HasLogged().{|LOGA007:Containing(\"joined \", StringComparison.Ordinal)|};", "Matching(OrderLogLogDefinitions.Joined)")]
    [Arguments("await Assert.That(collector).HasLogged().{|LOGA007:ContainingAll(StringComparison.Ordinal, \"Gate \", \"north\", \" closed\")|};", "Matching(OrderLogLogDefinitions.Closed)")]
    [Arguments("await Assert.That(collector).HasLogged().AtMostOncePer(TimeSpan.FromSeconds(1)).{|LOGA007:Containing(\"shipped\", StringComparison.Ordinal)|};", "Matching(OrderLogLogDefinitions.Shipped)")]
    public async Task Report_NeedsAMatch_NamesTheDefinitions(string statement, string definitions, CancellationToken cancellationToken)
    {
        var diagnostics = await AnalyzerHarness.VerifyAsync(InMethod(statement), Shop, cancellationToken);

        await Assert.That(diagnostics).HasSingleItem();
        await Assert.That(diagnostics[0].Severity).IsEqualTo(DiagnosticSeverity.Info);
        await Assert.That(diagnostics[0].GetMessage(CultureInfo.InvariantCulture)).EndsWith(": match the definition with " + Advice(definitions), StringComparison.Ordinal);
    }

    /// <summary>Returns the end of the message for a replacement.</summary>
    /// <param name="definitions">The call it names.</param>
    /// <returns>The call, with the choice behind one of two definitions.</returns>
    private static string Advice(string definitions)
        => definitions.StartsWith("MatchingAny", StringComparison.Ordinal) ? definitions + Choice : definitions;

    /// <summary>The message names the log methods, so the reader need not look them up.</summary>
    /// <param name="cancellationToken">The test's token.</param>
    [Test]
    public async Task Report_Message_IsExact(CancellationToken cancellationToken)
    {
        var diagnostics = await AnalyzerHarness.VerifyAsync(
            InMethod("await Assert.That(collector).HasLogged().{|LOGA007:Containing(\"declined\", StringComparison.Ordinal)|};"), Shop, cancellationToken);

        await Assert.That(diagnostics.Single().GetMessage(CultureInfo.InvariantCulture)).IsEqualTo(
            "The check fits Shop.OrderLog.Declined and Shop.OrderLog.Unreachable: match the definition with "
            + "MatchingAny(OrderLogLogDefinitions.Declined, OrderLogLogDefinitions.Unreachable); use Matching when the test means only one of them");
    }

    /// <summary>A constant level filter leaves out a template at another level, and <c>NotContaining</c> one with its text:
    /// with the text in two templates, the one the chain can match is named.</summary>
    /// <param name="statement">The marked statement.</param>
    /// <param name="definitions">The definitions the message names.</param>
    /// <param name="cancellationToken">The test's token.</param>
    [Test]
    [Arguments("await Assert.That(collector).HasLogged().AtLevel(LogLevel.Warning).{|LOGA007:Containing(\"declined\", StringComparison.Ordinal)|};", "Matching(OrderLogLogDefinitions.Declined)")]
    [Arguments("await Assert.That(collector).HasLogged().{|LOGA007:Containing(\"declined\", StringComparison.Ordinal)|}.AtLevelOrAbove(LogLevel.Error);", "Matching(OrderLogLogDefinitions.Unreachable)")]
    [Arguments("await Assert.That(collector).HasLogged().AtLevelOrBelow(LogLevel.Warning).{|LOGA007:Containing(\"declined\", StringComparison.Ordinal)|};", "Matching(OrderLogLogDefinitions.Declined)")]
    [Arguments("await Assert.That(collector).HasLogged().NotAtLevel(LogLevel.Warning).{|LOGA007:Containing(\"declined\", StringComparison.Ordinal)|};", "Matching(OrderLogLogDefinitions.Unreachable)")]
    [Arguments("await Assert.That(collector).HasLogged().ExcludingLevel(LogLevel.Error).{|LOGA007:Containing(\"declined\", StringComparison.Ordinal)|};", "Matching(OrderLogLogDefinitions.Declined)")]
    [Arguments("await Assert.That(collector).HasLoggedErrorOrAbove().{|LOGA007:Containing(\"declined\", StringComparison.Ordinal)|};", "Matching(OrderLogLogDefinitions.Unreachable)")]
    [Arguments("await Assert.That(collector).HasLoggedWarningOrAbove().{|LOGA007:Containing(\"declined\", StringComparison.Ordinal)|};", "MatchingAny(OrderLogLogDefinitions.Declined, OrderLogLogDefinitions.Unreachable)")]
    [Arguments("await Assert.That(collector).HasLogged().AtLevel(level).{|LOGA007:Containing(\"declined\", StringComparison.Ordinal)|};", "MatchingAny(OrderLogLogDefinitions.Declined, OrderLogLogDefinitions.Unreachable)")]
    [Arguments("await Assert.That(collector).HasLogged().AtAnyLevel(LogLevel.Error, LogLevel.Critical).{|LOGA007:Containing(\"declined\", StringComparison.Ordinal)|};", "Matching(OrderLogLogDefinitions.Unreachable)")]
    [Arguments("await Assert.That(collector).HasLogged().AtAnyLevel(LogLevel.Error, LogLevel.Warning).{|LOGA007:Containing(\"declined\", StringComparison.Ordinal)|};", "MatchingAny(OrderLogLogDefinitions.Declined, OrderLogLogDefinitions.Unreachable)")]
    [Arguments("await Assert.That(collector).HasLogged().AtAnyLevel(LogLevel.Error, level).{|LOGA007:Containing(\"declined\", StringComparison.Ordinal)|};", "MatchingAny(OrderLogLogDefinitions.Declined, OrderLogLogDefinitions.Unreachable)")]
    [Arguments("await Assert.That(collector).HasLogged().AtAnyLevel(new LogLevel[2]).{|LOGA007:Containing(\"declined\", StringComparison.Ordinal)|};", "MatchingAny(OrderLogLogDefinitions.Declined, OrderLogLogDefinitions.Unreachable)")]
    [Arguments("await Assert.That(collector).HasLogged().{|LOGA007:Containing(\"declined\", StringComparison.Ordinal)|}.NotContaining(\"service\", StringComparison.Ordinal);", "Matching(OrderLogLogDefinitions.Declined)")]
    [Arguments("await Assert.That(collector).HasLogged().{|LOGA007:Containing(\"declined\", StringComparison.Ordinal)|}.NotContaining(\"SERVICE\", StringComparison.Ordinal);", "MatchingAny(OrderLogLogDefinitions.Declined, OrderLogLogDefinitions.Unreachable)")]
    [Arguments("await Assert.That(collector).HasLogged().{|LOGA007:Containing(\"declined\", StringComparison.Ordinal)|}.NotContaining(\"SERVICE\", StringComparison.OrdinalIgnoreCase);", "Matching(OrderLogLogDefinitions.Declined)")]
    [Arguments("await Assert.That(collector).HasLogged().{|LOGA007:Containing(\"declined\", StringComparison.Ordinal)|}.NotContaining(\"SERVICE\", StringComparison.InvariantCultureIgnoreCase);", "MatchingAny(OrderLogLogDefinitions.Declined, OrderLogLogDefinitions.Unreachable)")]
    [Arguments("await Assert.That(collector).HasLogged().{|LOGA007:Containing(\"declined\", StringComparison.Ordinal)|}.NotContaining(text, StringComparison.Ordinal);", "MatchingAny(OrderLogLogDefinitions.Declined, OrderLogLogDefinitions.Unreachable)")]
    [Arguments("await Assert.That(collector).HasLogged().AtLevel(LogLevel.Error).{|LOGA007:Containing(\"Stock level\", StringComparison.Ordinal)|};", "Matching(OrderLogLogDefinitions.Stock)")]
    [Arguments("await Assert.That(collector).HasLogged().AtLevelOrAbove(level).{|LOGA007:Containing(\"shipped\", StringComparison.Ordinal)|};", "Matching(OrderLogLogDefinitions.Shipped)")]
    public async Task Report_LevelOrExcludedText_LeavesOutTheOtherTemplate(string statement, string definitions, CancellationToken cancellationToken)
    {
        var diagnostics = await AnalyzerHarness.VerifyAsync(InMethod(statement), Shop, cancellationToken);

        await Assert.That(diagnostics.Single().GetMessage(CultureInfo.InvariantCulture)).EndsWith(" with " + Advice(definitions), StringComparison.Ordinal);
    }

    /// <summary>Each step of a sequence is a check of its own, with its own filters.</summary>
    /// <param name="cancellationToken">The test's token.</param>
    [Test]
    public Task Report_SequenceSteps_EachOnItsOwn(CancellationToken cancellationToken)
        => AnalyzerHarness.VerifyAsync(
            InMethod("""
                await Assert.That(collector).HasLoggedSequence()
                    .{|LOGA007:Containing("packed", StringComparison.Ordinal)|}
                    .Then().Matching(Shop.OrderLogLogDefinitions.Shipped).Containing("shipped", StringComparison.Ordinal)
                    .Step(Shop.OrderLogLogDefinitions.Received).Containing("received", StringComparison.Ordinal)
                    .Then().AtLevel(LogLevel.Error).{|LOGA007:Containing("declined", StringComparison.Ordinal)|}
                    .ThenAnyOrder(
                        s => s.{|LOGA007:Containing("received", StringComparison.Ordinal)|},
                        s => s.WithEventId(1).Containing("shipped", StringComparison.Ordinal))
                    .{|LOGA007:Containing("shipped", StringComparison.Ordinal)|};
                await Assert.That(collector).HasLoggedSequence().ThenAnyOrder(s => { s.{|LOGA007:Containing("packed", StringComparison.Ordinal)|}; });
                """),
            Shop,
            cancellationToken);

    /// <summary>Of the text checks of one check, the one the fewest templates explain is reported, the first on a
    /// tie.</summary>
    /// <param name="cancellationToken">The test's token.</param>
    [Test]
    public Task Report_SeveralTextChecks_OneReport(CancellationToken cancellationToken)
        => AnalyzerHarness.VerifyAsync(
            InMethod("""
                await Assert.That(collector).HasLogged().Containing("Order", StringComparison.Ordinal).{|LOGA007:Containing("shipped", StringComparison.Ordinal)|};
                await Assert.That(collector).HasLogged().{|LOGA007:Containing("shipped", StringComparison.Ordinal)|}.Containing(" to ", StringComparison.Ordinal).Containing("NYC", StringComparison.Ordinal);
                """),
            Shop,
            cancellationToken);

    /// <summary>The rule is silent where a definition is not clearly the better check, or the chain is not in view.</summary>
    /// <param name="statement">The statement.</param>
    /// <param name="cancellationToken">The test's token.</param>
    [Test]
    // The record of a method without parameters keeps the doubled braces of its template.
    [Arguments("await Assert.That(collector).HasLogged().Containing(\"Gate {north}\", StringComparison.Ordinal);")]
    // It can pass without a match: the text also excludes the line from a source without a definition.
    [Arguments("await Assert.That(collector).HasNotLogged().Containing(\"shipped\", StringComparison.Ordinal);")]
    [Arguments("await Assert.That(collector).HasLoggedNothing().Containing(\"shipped\", StringComparison.Ordinal);")]
    [Arguments("await Assert.That(collector).HasLogged().Containing(\"shipped\", StringComparison.Ordinal).Never();")]
    [Arguments("await Assert.That(collector).HasLogged().Containing(\"shipped\", StringComparison.Ordinal).AtMost(3);")]
    [Arguments("await Assert.That(collector).HasLogged().Containing(\"shipped\", StringComparison.Ordinal).Exactly(0);")]
    [Arguments("await Assert.That(collector).HasLogged().Containing(\"shipped\", StringComparison.Ordinal).AtLeast(0);")]
    [Arguments("await Assert.That(collector).HasLogged().Between(0, 2).Containing(\"shipped\", StringComparison.Ordinal);")]
    [Arguments("await Assert.That(collector).HasLogged().Containing(\"shipped\", StringComparison.Ordinal).Exactly(count);")]
    [Arguments("await Assert.That(collector).HasLoggedAtMost(2).Containing(\"shipped\", StringComparison.Ordinal);")]
    [Arguments("await Assert.That(collector).HasLoggedExactly(count).Containing(\"shipped\", StringComparison.Ordinal);")]
    [Arguments("await Assert.That(collector).HasLoggedAtLeast(0).Containing(\"shipped\", StringComparison.Ordinal);")]
    [Arguments("await Assert.That(collector).HasNotLogged().Containing(\"Payment\", StringComparison.Ordinal);")]
    [Arguments("await Assert.That(collector).HasLogged().Containing(\"Payment\", StringComparison.Ordinal).AtMost(3);")]
    // No template explains the text.
    [Arguments("await Assert.That(collector).HasLogged().Containing(\"SHIPPED\", StringComparison.Ordinal);")]
    [Arguments("await Assert.That(collector).HasLogged().Containing(\"Order 42 shipped\", StringComparison.Ordinal);")]
    [Arguments("await Assert.That(collector).HasLogged().Containing(\"Order  shipped\", StringComparison.Ordinal);")]
    [Arguments("await Assert.That(collector).HasLogged().Containing(\"OrderId\", StringComparison.Ordinal);")]
    [Arguments("await Assert.That(collector).HasLogged().Containing(\"Application started\", StringComparison.Ordinal);")]
    [Arguments("await Assert.That(collector).HasLogged().Containing(\"Vault opened\", StringComparison.Ordinal);")]
    [Arguments("await Assert.That(collector).HasLogged().Containing(\"Lane  joined\", StringComparison.Ordinal);")]
    [Arguments("await Assert.That(collector).HasLogged().Containing(\"unclosed\", StringComparison.Ordinal);")]
    [Arguments("await Assert.That(collector).HasLogged().ContainingAll(StringComparison.Ordinal, \"shipped\", \"NYC\");")]
    [Arguments("await Assert.That(collector).HasLogged().ContainingAny(StringComparison.Ordinal, \"shipped\", \"NYC\");")]
    [Arguments("await Assert.That(collector).HasLogged().AtLevel(LogLevel.Error).Containing(\"shipped\", StringComparison.Ordinal);")]
    [Arguments("await Assert.That(collector).HasLogged().AtAnyLevel(LogLevel.Error, LogLevel.Critical).Containing(\"shipped\", StringComparison.Ordinal);")]
    [Arguments("await Assert.That(collector).HasLogged().Containing(\"shipped\", StringComparison.Ordinal).NotContaining(\" to \", StringComparison.Ordinal);")]
    // Two methods share the name, so neither has a definition.
    [Arguments("await Assert.That(collector).HasLogged().Containing(\"Twice named, once\", StringComparison.Ordinal);")]
    // A text or a comparison that is not a constant, or a text that says nothing.
    [Arguments("await Assert.That(collector).HasLogged().Containing(text, StringComparison.Ordinal);")]
    [Arguments("await Assert.That(collector).HasLogged().Containing(\"shipped\", comparison);")]
    [Arguments("await Assert.That(collector).HasLogged().ContainingAll(StringComparison.Ordinal, \"shipped\", text);")]
    [Arguments("await Assert.That(collector).HasLogged().ContainingAny(StringComparison.Ordinal, new string[2]);")]
    [Arguments("await Assert.That(collector).HasLogged().ContainingAny(StringComparison.Ordinal, text.Split(','));")]
    [Arguments("await Assert.That(collector).HasLogged().ContainingAll(StringComparison.Ordinal);")]
    [Arguments("await Assert.That(collector).HasLogged().Containing(\"{\", StringComparison.Ordinal);")]
    [Arguments("await Assert.That(collector).HasLogged().Containing(null!, StringComparison.Ordinal);")]
    // Compared by culture: under the one of a test run it can fail where the definition matches (a Turkish one does not
    // take I for i).
    [Arguments("await Assert.That(collector).HasLogged().Containing(\"shipped\", StringComparison.CurrentCulture);")]
    [Arguments("await Assert.That(collector).HasLogged().Containing(\"SHIPPED\", StringComparison.CurrentCultureIgnoreCase);")]
    [Arguments("await Assert.That(collector).HasLogged().Containing(\"shipped\", StringComparison.InvariantCulture);")]
    [Arguments("await Assert.That(collector).HasLogged().Containing(\"SHIPPED\", StringComparison.InvariantCultureIgnoreCase);")]
    [Arguments("await Assert.That(collector).HasLogged().ContainingAll(StringComparison.CurrentCultureIgnoreCase, \"SHIPPED\", \"TO\");")]
    [Arguments("await Assert.That(collector).HasLogged().ContainingAny(StringComparison.CurrentCultureIgnoreCase, \"SHIPPED\", \"PACKED\");")]
    // One code name: the line can have it from a value.
    [Arguments("await Assert.That(collector).HasLogged().Containing(\"GetStatus\", StringComparison.Ordinal);")]
    [Arguments("await Assert.That(collector).HasLogged().ContainingAll(StringComparison.Ordinal, \"GetStatus\", \"failed\");")]
    // By identity already, or with a filter the chain does not show.
    [Arguments("await Assert.That(collector).HasLogged().Matching(Shop.OrderLogLogDefinitions.Shipped).Containing(\"shipped\", StringComparison.Ordinal);")]
    [Arguments("await Assert.That(collector).HasLogged().Containing(\"shipped\", StringComparison.Ordinal).WithEventId(1);")]
    [Arguments("await Assert.That(collector).HasLogged().WithEventIdIn(1, 2).Containing(\"shipped\", StringComparison.Ordinal);")]
    [Arguments("await Assert.That(collector).HasLogged().WithEventIdInRange(1, 2).Containing(\"shipped\", StringComparison.Ordinal);")]
    [Arguments("await Assert.That(collector).HasLogged().WithEventName(\"Shipped\").Containing(\"shipped\", StringComparison.Ordinal);")]
    [Arguments("await Assert.That(collector).HasLogged().WithMessageTemplate(\"Order {OrderId} shipped to {City}\").Containing(\"shipped\", StringComparison.Ordinal);")]
    [Arguments("await Assert.That(collector).HasLogged().MatchingCall(static logger => Shop.OrderLog.Shipped(logger, 42, \"NYC\")).Containing(\"shipped\", StringComparison.Ordinal);")]
    [Arguments("await Assert.That(collector).HasLogged().MatchingAll(LogFilter.WithEventId(1)).Containing(\"shipped\", StringComparison.Ordinal);")]
    [Arguments("await Assert.That(collector).HasLogged().MatchingAny(LogFilter.WithCategory(\"A\")).Containing(\"shipped\", StringComparison.Ordinal);")]
    [Arguments("await Assert.That(collector).HasLogged().WithFilter(LogFilter.WithEventId(1)).Containing(\"shipped\", StringComparison.Ordinal);")]
    [Arguments("await Assert.That(collector).HasLogged().Not(LogFilter.WithEventId(1)).Containing(\"shipped\", StringComparison.Ordinal);")]
    [Arguments("await Assert.That(collector).HasLogged().Where(static record => record.Id.Id is 77).Containing(\"shipped\", StringComparison.Ordinal);")]
    [Arguments("await Assert.That(collector).HasLogged().WithMessage(static message => message.Length > 9).Containing(\"shipped\", StringComparison.Ordinal);")]
    [Arguments("await Assert.That(collector).HasLogged().When(count > 1, b => b.Never()).Containing(\"shipped\", StringComparison.Ordinal);")]
    [Arguments("await Assert.That(collector).HasLogged().When(count > 1, b => b.Containing(\"shipped\", StringComparison.Ordinal));")]
    // The chain can get a count elsewhere.
    [Arguments("var chain = Assert.That(collector).HasLogged().Containing(\"shipped\", StringComparison.Ordinal); await chain.Never();")]
    [Arguments("var chain = Assert.That(collector).HasLogged(); await chain.Containing(\"shipped\", StringComparison.Ordinal);")]
    [Arguments("HasLoggedAssertion Chain() => Assert.That(collector).HasLogged().Containing(\"shipped\", StringComparison.Ordinal); await Chain().Never();")]
    [Arguments("await Assert.That(collector).AssertAllAsync(c => { HasLoggedAssertion Chain() => c.HasLogged().Containing(\"shipped\", StringComparison.Ordinal); return Chain().Never(); });")]
    [Arguments("Task Of(HasLoggedAssertion chain) => Task.FromResult(chain.Containing(\"shipped\", StringComparison.Ordinal)); await Of(Assert.That(collector).HasLogged());")]
    [Arguments("Task Of(Func<HasLoggedAssertion, HasLoggedAssertion> filter) => Task.CompletedTask; await Of(c => c.Containing(\"shipped\", StringComparison.Ordinal));")]
    [Arguments("await ((HasLoggedAssertion)Assert.That(collector).HasLogged()).Containing(\"shipped\", StringComparison.Ordinal);")]
    [Arguments("Func<HasLoggedAssertion> chain = () => Assert.That(collector).HasLogged().Containing(\"shipped\", StringComparison.Ordinal); await chain().Never();")]
    [Arguments("async Task None(Func<FakeLogCollector, HasLoggedAssertion> chain) => await chain(collector).Never(); await None(c => Assert.That(c).HasLogged().Containing(\"shipped\", StringComparison.Ordinal));")]
    [Arguments("await Assert.That(collector).HasLoggedSequence().ThenAnyOrder(s => { s.WithEventId(77); s.Containing(\"shipped\", StringComparison.Ordinal); });")]
    [Arguments("await Assert.That(collector).HasLoggedSequence().ThenAnyOrder(s => { s.Containing(\"shipped\", StringComparison.Ordinal); s.Containing(\" to \", StringComparison.Ordinal); });")]
    [Arguments("await Assert.That(collector).HasLoggedSequence().ThenAnyOrder(s => s.When(count > 1, b => b.Containing(\"shipped\", StringComparison.Ordinal)));")]
    [Arguments("await (Assert.That(collector).HasLogged().Containing)(\"shipped\", StringComparison.Ordinal);")]
    [Arguments("await Assert.That(collector).HasLogged()?.Containing(\"shipped\", StringComparison.Ordinal)!;")]
    [Arguments("await Assert.That(collector).HasLogged().When(count > 1, b => { _ = b.Containing(\"shipped\", StringComparison.Ordinal); });")]
    // Another method of the name.
    [Arguments("await Assert.That(\"Order shipped\").Contains(\"shipped\", StringComparison.Ordinal); LogFilter.Containing(\"shipped\", StringComparison.Ordinal);")]
    [Arguments("await Assert.That(collector).HasLogged().NotContaining(\"shipped\", StringComparison.Ordinal);")]
    [Arguments("await Assert.That(collector).HasLogged().ContainingAnywhere(\"shipped\", StringComparison.Ordinal);")]
    public Task Silent_WhereADefinitionIsNotTheBetterCheck(string statement, CancellationToken cancellationToken)
        => AnalyzerHarness.VerifyAsync(InMethod(statement), Shop, cancellationToken);

    /// <summary>An assembly that names the project in <c>InternalsVisibleTo</c> without an opt-in is read too: the message
    /// asks for the attribute, and there is no fix.</summary>
    /// <param name="cancellationToken">The test's token.</param>
    [Test]
    public async Task Report_NoOptIn_AsksForIt(CancellationToken cancellationToken)
    {
        var diagnostics = await AnalyzerHarness.VerifyNoFixAsync(
            InMethod("await Assert.That(collector).HasLogged().{|LOGA007:Containing(\"declined\", StringComparison.Ordinal)|};").Replace(OptIn, string.Empty, StringComparison.Ordinal),
            Shop,
            cancellationToken);

        await Assert.That(diagnostics.Single().GetMessage(CultureInfo.InvariantCulture)).EndsWith(
            "MatchingAny(OrderLogLogDefinitions.Declined, OrderLogLogDefinitions.Unreachable), after a GenerateLogDefinitions attribute for assembly 'Shop'" + Choice,
            StringComparison.Ordinal);
    }

    /// <summary>Nothing is reported for a type whose class could not be generated or, without the attribute, could not be
    /// with it (LOGA004), nor for an assembly that is neither opted in nor a friend.</summary>
    /// <param name="cancellationToken">The test's token.</param>
    [Test]
    public async Task Silent_NoDefinitionToUse(CancellationToken cancellationToken)
    {
        const string Check = "await Assert.That(collector).HasLogged().Containing(\"shipped\", StringComparison.Ordinal);";
        const string Taken = "\nnamespace Shop { internal static class OrderLogLogDefinitions; }";
        await AnalyzerHarness.VerifyAsync(InMethod(Check) + Taken, Shop, cancellationToken);
        await AnalyzerHarness.VerifyAsync(InMethod(Check).Replace(OptIn, string.Empty, StringComparison.Ordinal) + Taken, Shop, cancellationToken);

        var stranger = AnalyzerHarness.Assembly("Stranger", """
            using Microsoft.Extensions.Logging;

            public static class PublicLog
            {
                [LoggerMessage(EventId = 1, Level = LogLevel.Information, Message = "Order shipped")]
                public static void Shipped(ILogger logger) { }
            }
            """);
        await AnalyzerHarness.VerifyAsync(InMethod(Check).Replace(OptIn, string.Empty, StringComparison.Ordinal), [stranger], cancellationToken);
    }

    /// <summary>The analyzer rejects a missing context, as every public method does.</summary>
    /// <param name="cancellationToken">The test's token.</param>
    [Test]
    public async Task Initialize_NullContext_Throws(CancellationToken cancellationToken)
    {
        cancellationToken.ThrowIfCancellationRequested();
        await Assert.That(static () => new TextMatchAnalyzer().Initialize(null!)).Throws<ArgumentNullException>();
    }

    /// <summary>The definitions of a shared test-utilities assembly are used like the project's own, also when the product
    /// itself does not name the project, only the utilities do.</summary>
    /// <param name="productNamesTheProject">Whether the product names the project in <c>InternalsVisibleTo</c>.</param>
    /// <param name="cancellationToken">The test's token.</param>
    [Test]
    [Arguments(true)]
    [Arguments(false)]
    public async Task Report_SharedClass_IsUsed(bool productNamesTheProject, CancellationToken cancellationToken)
    {
        var product = productNamesTheProject
            ? SharedShop()
            : AnalyzerHarness.Assembly("Shop", ShopSource.Replace("Snippet", "Utilities", StringComparison.Ordinal).Replace("internal", "public", StringComparison.Ordinal));

        var diagnostics = await AnalyzerHarness.VerifyAsync(
            InMethod("await Assert.That(collector).HasLogged().{|LOGA007:Containing(\"shipped\", StringComparison.Ordinal)|};").Replace(OptIn, string.Empty, StringComparison.Ordinal),
            [product, Utilities("Utilities", product)],
            cancellationToken);

        await Assert.That(diagnostics.Single().GetMessage(CultureInfo.InvariantCulture)).EndsWith(" with Matching(OrderLogLogDefinitions.Shipped)", StringComparison.Ordinal);
    }

    /// <summary>Two shared classes of one name are ambiguous in code, so neither is named, with and without the project's
    /// own attribute.</summary>
    /// <param name="cancellationToken">The test's token.</param>
    [Test]
    public async Task Silent_TwoSharedClasses(CancellationToken cancellationToken)
    {
        var product = SharedShop();
        MetadataReference[] references = [product, Utilities("Utilities", product), Utilities("MoreUtilities", product)];
        var source = InMethod("await Assert.That(collector).HasLogged().Containing(\"shipped\", StringComparison.Ordinal);");

        await AnalyzerHarness.VerifyAsync(source, references, cancellationToken);
        await AnalyzerHarness.VerifyAsync(source.Replace(OptIn, string.Empty, StringComparison.Ordinal), references, cancellationToken);
    }

    /// <summary>Of two products with a method of the same full name, a check on the text of the one without a definition
    /// does not name the definition of the other: the project opts in the first only, or both (LOGA003).</summary>
    /// <param name="cancellationToken">The test's token.</param>
    [Test]
    public async Task Silent_DefinitionOfAnotherProduct(CancellationToken cancellationToken)
    {
        MetadataReference[] products = [Product("First", "Pump started"), Product("Second", "Worker running")];
        var first = InMethod("""
            await Assert.That(collector).HasLogged().{|LOGA007:Containing("Pump started", StringComparison.Ordinal)|};
            await Assert.That(collector).HasLogged().Containing("Worker running", StringComparison.Ordinal);
            """).Replace("Shop.OrderLog", "First", StringComparison.Ordinal);
        await AnalyzerHarness.VerifyAsync(first, products, cancellationToken);

        var both = InMethod("await Assert.That(collector).HasLogged().Containing(\"Pump started\", StringComparison.Ordinal);")
            .Replace(OptIn, "[assembly: GenerateLogDefinitions(typeof(First))]\n[assembly: GenerateLogDefinitions(typeof(Second))]\n", StringComparison.Ordinal);
        await AnalyzerHarness.VerifyAsync(both, products, cancellationToken);

        static MetadataReference Product(string name, string message) => AnalyzerHarness.Assembly(name, $$"""
            using Microsoft.Extensions.Logging;

            [assembly: System.Runtime.CompilerServices.InternalsVisibleTo("Snippet")]

            public static class {{name}};

            namespace Common
            {
                internal static class Log
                {
                    [LoggerMessage(EventId = 1, Level = LogLevel.Information, Message = "{{message}}")]
                    internal static void Started(ILogger logger) { }
                }
            }
            """);
    }

    /// <summary>Two types of one assembly whose generated classes would have one name get none (LOGA003), so a check on
    /// their texts is left alone: with the attribute, and without it, as the attribute would not help. Another type of the
    /// assembly is reported as always, also one whose class name only a type without a definition has.</summary>
    /// <param name="optIn">Whether the project opts in the assembly.</param>
    /// <param name="cancellationToken">The test's token.</param>
    [Test]
    [Arguments(true)]
    [Arguments(false)]
    public async Task Silent_TwoTypesOfOneClassName(bool optIn, CancellationToken cancellationToken)
    {
        var product = AnalyzerHarness.Assembly("Plant", """
            using Microsoft.Extensions.Logging;

            [assembly: System.Runtime.CompilerServices.InternalsVisibleTo("Snippet")]

            public static class Pump
            {
                internal static class Log
                {
                    [LoggerMessage(EventId = 1, Level = LogLevel.Information, Message = "Pump started")]
                    internal static void Started(ILogger logger) { }
                }
            }

            internal static class Pump_Log
            {
                [LoggerMessage(EventId = 2, Level = LogLevel.Information, Message = "Valve opened")]
                internal static void Opened(ILogger logger) { }
            }

            internal static class TankLog
            {
                [LoggerMessage(EventId = 3, Level = LogLevel.Information, Message = "Tank filled")]
                internal static void Filled(ILogger logger) { }
            }

            internal static class Fan
            {
                internal static class Log
                {
                    [LoggerMessage(EventId = 4, Level = LogLevel.Information, Message = "Fan on")]
                    internal static void Turned(ILogger logger) { }

                    [LoggerMessage(EventId = 5, Level = LogLevel.Information, Message = "Fan at {Speed}")]
                    internal static void Turned(ILogger logger, int speed) { }
                }
            }

            internal static class Fan_Log
            {
                [LoggerMessage(EventId = 6, Level = LogLevel.Information, Message = "Fan stopped")]
                internal static void Stopped(ILogger logger) { }
            }
            """);
        var source = InMethod("""
            await Assert.That(collector).HasLogged().Containing("Pump started", StringComparison.Ordinal);
            await Assert.That(collector).HasLogged().Containing("Valve opened", StringComparison.Ordinal);
            await Assert.That(collector).HasLogged().{|LOGA007:Containing("Tank filled", StringComparison.Ordinal)|};
            await Assert.That(collector).HasLogged().{|LOGA007:Containing("Fan stopped", StringComparison.Ordinal)|};
            """).Replace(OptIn, optIn ? "[assembly: GenerateLogDefinitions(typeof(Pump))]\n" : string.Empty, StringComparison.Ordinal);

        await AnalyzerHarness.VerifyAsync(source, [product], cancellationToken);
    }

    /// <summary>A text that a method of each of two products has is reported only when the project can have both definitions:
    /// not when opting in a second product takes a class away, as both have a type for it (LOGA003). That type can be the one
    /// of the method or another one.</summary>
    /// <param name="firstOptedIn">Whether the project opts in the first product already.</param>
    /// <param name="second">The type of the second product that logs the text.</param>
    /// <param name="other">Another type of the second product.</param>
    /// <param name="advice">The end of the message, or <see langword="null"/> for no report.</param>
    /// <param name="cancellationToken">The test's token.</param>
    [Test]
    [Arguments(false, "PumpLog", "TankLog", null)]
    [Arguments(false, "MotorLog", "PumpLog", null)]
    [Arguments(true, "MotorLog", "PumpLog", null)]
    [Arguments(false, "MotorLog", "TankLog", "MatchingAny(PumpLogLogDefinitions.Started, MotorLogLogDefinitions.Started), after a GenerateLogDefinitions attribute for assembly 'First' and 'Second'")]
    [Arguments(true, "MotorLog", "TankLog", "MatchingAny(PumpLogLogDefinitions.Started, MotorLogLogDefinitions.Started), after a GenerateLogDefinitions attribute for assembly 'Second'")]
    public async Task Report_TwoProducts_OnlyWhenBothCanBeOptedIn(bool firstOptedIn, string second, string other, string? advice, CancellationToken cancellationToken)
    {
        MetadataReference[] products =
        [
            AnalyzerHarness.Assembly("First", Header + "public static class First;\n" + LogType("PumpLog", "Motor started")),
            AnalyzerHarness.Assembly("Second", Header + LogType(second, "Motor started") + LogType(other, "Tank filled")),
        ];
        const string check = "Containing(\"Motor started\", StringComparison.Ordinal)";
        var source = InMethod("await Assert.That(collector).HasLogged()." + (advice is null ? check : "{|LOGA007:" + check + "|}") + ";")
            .Replace(OptIn, firstOptedIn ? "[assembly: GenerateLogDefinitions(typeof(First))]\n" : string.Empty, StringComparison.Ordinal);

        var diagnostics = await AnalyzerHarness.VerifyAsync(source, products, cancellationToken);

        await Assert.That(diagnostics.SingleOrDefault()?.GetMessage(CultureInfo.InvariantCulture)?.Split(" with ")[^1]).IsEqualTo(advice is null ? null : advice + Choice);
    }

    /// <summary>The definition of a shared class that was generated from another build of the product is not named: its event is
    /// not the one the product logs.</summary>
    /// <param name="cancellationToken">The test's token.</param>
    [Test]
    public async Task Silent_SharedClassOfAnotherBuild(CancellationToken cancellationToken)
    {
        var older = AnalyzerHarness.Assembly("Shop", ShopSource
            .Replace("InternalsVisibleTo(\"Snippet\")", "InternalsVisibleTo(\"Utilities\")", StringComparison.Ordinal)
            .Replace("EventId = 1,", "EventId = 101,", StringComparison.Ordinal));
        var source = InMethod("""
            await Assert.That(collector).HasLogged().Containing("shipped", StringComparison.Ordinal);
            await Assert.That(collector).HasLogged().{|LOGA007:Containing("packed", StringComparison.Ordinal)|};
            """).Replace(OptIn, string.Empty, StringComparison.Ordinal);

        await AnalyzerHarness.VerifyAsync(source, [SharedShop(), Utilities("Utilities", older)], cancellationToken);
    }

    /// <summary>The start of a product that names the project.</summary>
    private const string Header = """
        using Microsoft.Extensions.Logging;

        [assembly: System.Runtime.CompilerServices.InternalsVisibleTo("Snippet")]


        """;

    /// <summary>Returns a type with one log method.</summary>
    /// <param name="name">The type name.</param>
    /// <param name="message">The message.</param>
    /// <returns>The source.</returns>
    private static string LogType(string name, string message) => $$"""
        internal static class {{name}}
        {
            [LoggerMessage(EventId = 1, Level = LogLevel.Information, Message = "{{message}}")]
            internal static void Started(ILogger logger) { }
        }

        """;

    /// <summary>Returns the product, which names a test-utilities assembly too.</summary>
    /// <returns>The metadata reference.</returns>
    private static MetadataReference SharedShop()
        => AnalyzerHarness.Assembly("Shop", ShopSource.Replace(
            "InternalsVisibleTo(\"Snippet\")",
            "InternalsVisibleTo(\"Snippet\"), System.Runtime.CompilerServices.InternalsVisibleTo(\"Utilities\"), System.Runtime.CompilerServices.InternalsVisibleTo(\"MoreUtilities\")",
            StringComparison.Ordinal));

    /// <summary>Returns a test-utilities assembly that opts in the product and names the project.</summary>
    /// <param name="name">The assembly name.</param>
    /// <param name="product">The product.</param>
    /// <returns>The metadata reference.</returns>
    private static MetadataReference Utilities(string name, MetadataReference product)
        => AnalyzerHarness.Assembly(
            name, "using LogAssertions;\n[assembly: System.Runtime.CompilerServices.InternalsVisibleTo(\"Snippet\")]\n" + OptIn, product);
}
