using System;
using System.Globalization;
using System.Threading;
using System.Threading.Tasks;
using LogAssertions.CodeFixes;

namespace LogAssertions.TUnit.Tests.Analyzers;

/// <summary>Tests for <see cref="TextMatchCodeFixProvider"/>: the exact text after the fix, one diagnostic at a time and all
/// at once.</summary>
[Category("Analyzer")]
[Timeout(120_000)]
internal sealed class TextMatchCodeFixTests
{
    /// <summary>The using directives of a snippet after a fix that adds the product's namespace.</summary>
    private static readonly string UsingsWithShop = AnalyzerHarness.Usings.Replace(
        "using Microsoft.Extensions.Logging.Testing;\n", "using Microsoft.Extensions.Logging.Testing;\nusing Shop;\n", StringComparison.Ordinal);

    /// <summary>The check matches the definition, the rest of the chain and its layout stay, and the file gets the using
    /// directive.</summary>
    /// <param name="cancellationToken">The test's token.</param>
    [Test]
    public Task Fix_OneAndTwoDefinitions_AddsTheUsing(CancellationToken cancellationToken)
        => AnalyzerHarness.VerifyFixAsync(
            TextMatchAnalyzerTests.InMethod("""
                // The order went out.
                await Assert.That(collector).HasLogged()
                    .AtLevel(LogLevel.Information)
                    .{|LOGA007:Containing("shipped", StringComparison.Ordinal)|} // the line
                    .Containing("NYC", StringComparison.Ordinal).Once();
                await Assert.That(collector).HasLogged().{|LOGA007:Containing(
                    "declined",
                    StringComparison.Ordinal)|};
                """),
            UsingsWithShop + TextMatchAnalyzerTests.InMethod("""
                // The order went out.
                await Assert.That(collector).HasLogged()
                    .AtLevel(LogLevel.Information)
                    .Matching(OrderLogLogDefinitions.Shipped) // the line
                    .Containing("NYC", StringComparison.Ordinal).Once();
                await Assert.That(collector).HasLogged().MatchingAny(OrderLogLogDefinitions.Declined, OrderLogLogDefinitions.Unreachable);
                """),
            TextMatchAnalyzerTests.Shop,
            cancellationToken);

    /// <summary>The other text checks of the same check that every matched template passes are removed, before and after the
    /// reported one, also one that many templates pass and a code name. A text that is a value of the record stays, and so
    /// does one that only some of the matched templates pass.</summary>
    /// <param name="cancellationToken">The test's token.</param>
    [Test]
    public Task Fix_RedundantTextChecks_AreRemoved(CancellationToken cancellationToken)
        => AnalyzerHarness.VerifyFixAsync(
            TextMatchAnalyzerTests.InMethod("""
                await Assert.That(collector).HasLogged()
                    .Containing("Order", StringComparison.Ordinal)
                    .{|LOGA007:Containing("shipped", StringComparison.Ordinal)|}
                    .Containing(" to ", StringComparison.Ordinal).Containing("NYC", StringComparison.Ordinal)
                    .Containing("Order ", StringComparison.Ordinal);
                await Assert.That(collector).HasLogged().Containing("Payment", StringComparison.Ordinal).{|LOGA007:Containing("received", StringComparison.Ordinal)|};
                await Assert.That(collector).HasLogged().{|LOGA007:Containing("failed at", StringComparison.Ordinal)|}.Containing("GetStatus", StringComparison.Ordinal);
                await Assert.That(collector).HasLogged().{|LOGA007:Containing("declined", StringComparison.Ordinal)|}.Containing("order", StringComparison.OrdinalIgnoreCase);
                """),
            UsingsWithShop + TextMatchAnalyzerTests.InMethod("""
                await Assert.That(collector).HasLogged()
                    .Matching(OrderLogLogDefinitions.Shipped).Containing("NYC", StringComparison.Ordinal);
                await Assert.That(collector).HasLogged().Matching(OrderLogLogDefinitions.Received);
                await Assert.That(collector).HasLogged().Matching(OrderLogLogDefinitions.StatusFailed);
                await Assert.That(collector).HasLogged().MatchingAny(OrderLogLogDefinitions.Declined, OrderLogLogDefinitions.Unreachable).Containing("order", StringComparison.OrdinalIgnoreCase);
                """),
            TextMatchAnalyzerTests.Shop,
            cancellationToken);

    /// <summary>Another text check that compares by culture stays: under the culture of a test run it can fail where the
    /// definition matches (a Turkish one does not take <c>I</c> for <c>i</c>).</summary>
    /// <param name="comparison">The comparison.</param>
    /// <param name="stays">Whether the other check stays.</param>
    /// <param name="cancellationToken">The test's token.</param>
    [Test]
    [Arguments("CurrentCulture", true)]
    [Arguments("CurrentCultureIgnoreCase", true)]
    [Arguments("InvariantCulture", true)]
    [Arguments("InvariantCultureIgnoreCase", true)]
    [Arguments("Ordinal", false)]
    [Arguments("OrdinalIgnoreCase", false)]
    public Task Fix_CheckByCulture_Stays(string comparison, bool stays, CancellationToken cancellationToken)
    {
        var other = ".Containing(\"Order \", StringComparison." + comparison + ")";
        return AnalyzerHarness.VerifyFixAsync(
            TextMatchAnalyzerTests.InMethod("await Assert.That(collector).HasLogged().{|LOGA007:Containing(\"shipped\", StringComparison.Ordinal)|}" + other + ";"),
            UsingsWithShop + TextMatchAnalyzerTests.InMethod("await Assert.That(collector).HasLogged().Matching(OrderLogLogDefinitions.Shipped)" + (stays ? other : string.Empty) + ";"),
            TextMatchAnalyzerTests.Shop,
            cancellationToken);
    }

    /// <summary>Checks inside the lambdas of one statement are fixed together.</summary>
    /// <param name="cancellationToken">The test's token.</param>
    [Test]
    public Task Fix_Lambdas_FixedTogether(CancellationToken cancellationToken)
        => AnalyzerHarness.VerifyFixAsync(
            TextMatchAnalyzerTests.InMethod("""
                await Assert.That(collector).AssertAllAsync(
                    c => c.HasLogged().{|LOGA007:Containing("shipped", StringComparison.Ordinal)|}.Once(),
                    c => c.HasLoggedSequence()
                        .{|LOGA007:Containing("packed", StringComparison.Ordinal)|}
                        .ThenAnyOrder(s => s.{|LOGA007:Containing("received", StringComparison.Ordinal)|}, s => s.WithEventId(3)));
                """),
            UsingsWithShop + TextMatchAnalyzerTests.InMethod("""
                await Assert.That(collector).AssertAllAsync(
                    c => c.HasLogged().Matching(OrderLogLogDefinitions.Shipped).Once(),
                    c => c.HasLoggedSequence()
                        .Matching(OrderLogLogDefinitions.Packed)
                        .ThenAnyOrder(s => s.Matching(OrderLogLogDefinitions.Received), s => s.WithEventId(3)));
                """),
            TextMatchAnalyzerTests.Shop,
            cancellationToken);

    /// <summary>Comments and directives before the arguments of the reported call stay.</summary>
    /// <param name="cancellationToken">The test's token.</param>
    [Test]
    public Task Fix_CommentsBeforeTheArguments_Stay(CancellationToken cancellationToken)
        => AnalyzerHarness.VerifyFixAsync(
            TextMatchAnalyzerTests.InMethod("""
                await Assert.That(collector).HasLogged() // all of them
                    // the line
                    .{|LOGA007:Containing /* its text */ ("shipped", StringComparison.Ordinal)|}
                #if !SLOW
                    .Once()
                #endif
                    ;
                """),
            UsingsWithShop + TextMatchAnalyzerTests.InMethod("""
                await Assert.That(collector).HasLogged() // all of them
                    // the line
                    .Matching /* its text */ (OrderLogLogDefinitions.Shipped)
                #if !SLOW
                    .Once()
                #endif
                    ;
                """),
            TextMatchAnalyzerTests.Shop,
            cancellationToken);

    /// <summary>A comment that the fix would remove with a call or its arguments is not lost: there is no fix, and the
    /// report stays.</summary>
    /// <param name="cancellationToken">The test's token.</param>
    [Test]
    public Task NoFix_CommentWouldBeLost(CancellationToken cancellationToken)
        => AnalyzerHarness.VerifyNoFixAsync(
            TextMatchAnalyzerTests.InMethod("""
                await Assert.That(collector).HasLogged().{|LOGA007:Containing("shipped" /* to the city */, StringComparison.Ordinal)|};
                await Assert.That(collector).HasLogged()
                    .{|LOGA007:Containing("shipped", StringComparison.Ordinal)|}
                    // and the city follows
                    .Containing(" to ", StringComparison.Ordinal);
                """),
            TextMatchAnalyzerTests.Shop,
            cancellationToken);

    /// <summary>The definition is written as the file can name it: with an alias or a <c>using static</c> it has already, by
    /// its namespace when another type has the name, and without a new using directive inside its own namespace.</summary>
    /// <param name="before">The code before the class.</param>
    /// <param name="matched">The argument of the call the fix writes.</param>
    /// <param name="cancellationToken">The test's token.</param>
    [Test]
    [Arguments("using Definitions = Shop.OrderLogLogDefinitions;\n", "Definitions.Shipped")]
    [Arguments("using static Shop.OrderLogLogDefinitions;\n", "Shipped")]
    [Arguments("using Shop;\n", "OrderLogLogDefinitions.Shipped")]
    [Arguments("namespace Shop.Tests;\n", "OrderLogLogDefinitions.Shipped")]
    [Arguments("namespace Checks;\ninternal static class OrderLogLogDefinitions;\n", "Shop.OrderLogLogDefinitions.Shipped")]
    public Task Fix_NamesInTheFile_AreRespected(string before, string matched, CancellationToken cancellationToken)
    {
        var isUsing = before.StartsWith("using", StringComparison.Ordinal);
        var source = (isUsing ? before + TextMatchAnalyzerTests.OptIn : TextMatchAnalyzerTests.OptIn + before) + """
            public class Checks
            {
                public async Task Check(FakeLogCollector collector)
                    => await Assert.That(collector).HasLogged().CHECK;
            }
            """;
        return AnalyzerHarness.VerifyFixAsync(
            source.Replace("CHECK", "{|LOGA007:Containing(\"shipped\", StringComparison.Ordinal)|}", StringComparison.Ordinal),
            AnalyzerHarness.Usings + source.Replace("CHECK", "Matching(" + matched + ")", StringComparison.Ordinal),
            TextMatchAnalyzerTests.Shop,
            cancellationToken);
    }

    /// <summary>A class in the global namespace needs no using directive, and a definition named like a keyword is escaped,
    /// in the message too.</summary>
    /// <param name="cancellationToken">The test's token.</param>
    [Test]
    public async Task Fix_GlobalNamespaceAndKeyword_AreWrittenRight(CancellationToken cancellationToken)
    {
        var product = AnalyzerHarness.Assembly("Edge", """
            using Microsoft.Extensions.Logging;

            public static class GlobalLog
            {
                [LoggerMessage(EventId = 1, Level = LogLevel.Information, Message = "An event came")]
                public static void @event(ILogger logger) { }
            }
            """);
        const string Source = """
            [assembly: GenerateLogDefinitions(typeof(GlobalLog))]
            public class Checks
            {
                public async Task Check(FakeLogCollector collector)
                    => await Assert.That(collector).HasLogged().CHECK;
            }
            """;
        var marked = Source.Replace("CHECK", "{|LOGA007:Containing(\"event\", StringComparison.Ordinal)|}", StringComparison.Ordinal);
        var diagnostics = await AnalyzerHarness.VerifyAsync(marked, [product], cancellationToken);
        await Assert.That(diagnostics[0].GetMessage(CultureInfo.InvariantCulture)).EndsWith(" with Matching(GlobalLogLogDefinitions.@event)", StringComparison.Ordinal);
        await AnalyzerHarness.VerifyFixAsync(
            marked,
            AnalyzerHarness.Usings + Source.Replace("CHECK", "Matching(GlobalLogLogDefinitions.@event)", StringComparison.Ordinal),
            [product],
            cancellationToken);
    }
}
