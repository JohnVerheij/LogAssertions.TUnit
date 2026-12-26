using System;
using System.Globalization;
using System.Linq;
using System.Threading;
using System.Threading.Tasks;
using LogAssertions.Generator;
using Microsoft.CodeAnalysis;

namespace LogAssertions.TUnit.Tests.Analyzers;

/// <summary>Tests for how <see cref="TextMatchAnalyzer"/> counts the log methods that fit a check: by all its texts, its
/// property keys and its exception, and what it says when more than two fit (<c>LOGA008</c>).</summary>
[Category("Analyzer")]
[Timeout(120_000)]
internal sealed class TextMatchWholeCheckTests
{
    /// <summary>A product whose log methods share their words, as those of a real one do.</summary>
    private const string PlantSource = """
        using System;
        using Microsoft.Extensions.Logging;

        [assembly: System.Runtime.CompilerServices.InternalsVisibleTo("Snippet")]

        namespace Plant
        {
            internal static class LineLog
            {
                [LoggerMessage(EventId = 1, Level = LogLevel.Information, Message = "{Operation} completed")]
                internal static void Completed(ILogger logger, string operation) { }

                [LoggerMessage(EventId = 2, Level = LogLevel.Information, Message = "Plan {PlanId} completed")]
                internal static void PlanCompleted(ILogger logger, int planId) { }

                [LoggerMessage(EventId = 3, Level = LogLevel.Information, Message = "Cycle completed in {Elapsed} ms: {Objects} objects, {Plans} plans")]
                internal static void CycleCompleted(ILogger logger, int elapsed, int objects, int plans) { }

                [LoggerMessage(EventId = 4, Level = LogLevel.Information, Message = "Scan completed in {Elapsed} ms: {Objects} objects")]
                internal static void ScanCompleted(ILogger logger, int elapsed, int objects) { }

                [LoggerMessage(EventId = 5, Level = LogLevel.Error, Message = "Connection to {Host} failed")]
                internal static void ConnectionFailed(ILogger logger, Exception exception, string host) { }

                [LoggerMessage(EventId = 6, Level = LogLevel.Error, Message = "Connection to {Host} failed, giving up")]
                internal static void GaveUp(ILogger logger, string host) { }

                [LoggerMessage(EventId = 7, Level = LogLevel.Error, Message = "{Operation} failed")]
                internal static void Failed(ILogger logger, TimeoutException exception, string operation) { }

                [LoggerMessage(EventId = 8, Level = LogLevel.Error, Message = "{Operation} failed at {Step}")]
                internal static void StepFailed(ILogger logger, string operation, string step) { }

                [LoggerMessage(EventId = 9, Level = LogLevel.Warning, Message = "Upload failed, will retry")]
                internal static void UploadFailed(ILogger logger, Exception exception, int attempt) { }
            }
        }
        """;

    /// <summary>The opt-in of the product.</summary>
    private const string OptIn = "[assembly: GenerateLogDefinitions(typeof(Plant.LineLog))]\n";

    /// <summary>The product as metadata.</summary>
    private static readonly Lazy<MetadataReference[]> PlantReference = new(static () => [AnalyzerHarness.Assembly("Plant", PlantSource)]);

    /// <summary>Wraps a check in a test-like method.</summary>
    /// <param name="check">The calls after <c>HasLogged()</c>.</param>
    /// <returns>The source.</returns>
    private static string Check(string check) => TextMatchAnalyzerTests.InMethod("await Assert.That(collector).HasLogged()." + check + ";")
        .Replace(TextMatchAnalyzerTests.OptIn, OptIn, StringComparison.Ordinal);

    /// <summary>The methods that fit the whole check are counted, not the ones that have its first text: another text, a
    /// property key and an exception each leave out the methods that have none.</summary>
    /// <param name="check">The marked check.</param>
    /// <param name="definitions">The definitions the message names.</param>
    /// <param name="cancellationToken">The test's token.</param>
    [Test]
    [Arguments("{|LOGA007:Containing(\"completed\", StringComparison.Ordinal)|}.WithProperty(\"Operation\", \"Scan\")", "Matching(LineLogLogDefinitions.Completed)")]
    [Arguments("WithProperty(\"PlanId\", 7).{|LOGA007:Containing(\"completed\", StringComparison.Ordinal)|}", "Matching(LineLogLogDefinitions.PlanCompleted)")]
    [Arguments("{|LOGA007:Containing(\"completed\", StringComparison.Ordinal)|}.WithProperty(\"Objects\", static (int objects) => objects > 3)", "MatchingAny(LineLogLogDefinitions.CycleCompleted, LineLogLogDefinitions.ScanCompleted); use Matching when the test means only one of them")]
    [Arguments("{|LOGA007:Containing(\"completed\", StringComparison.Ordinal)|}.WithProperty(\"PlanId\", text.Length)", "Matching(LineLogLogDefinitions.PlanCompleted)")]
    [Arguments("{|LOGA007:Containing(\"completed\", StringComparison.Ordinal)|}.WithProperty(\"Operation\", text)", "Matching(LineLogLogDefinitions.Completed)")]
    // A record without the key passes these too, so they leave out no method.
    [Arguments("{|LOGA007:Containing(\"objects\", StringComparison.Ordinal)|}.WithProperty(\"Plans\", (string?)null)", "MatchingAny(LineLogLogDefinitions.CycleCompleted, LineLogLogDefinitions.ScanCompleted); use Matching when the test means only one of them")]
    [Arguments("{|LOGA007:Containing(\"objects\", StringComparison.Ordinal)|}.WithProperty(\"Plans\", static plans => plans is null)", "MatchingAny(LineLogLogDefinitions.CycleCompleted, LineLogLogDefinitions.ScanCompleted); use Matching when the test means only one of them")]
    [Arguments("{|LOGA007:Containing(\"objects\", StringComparison.Ordinal)|}.WithProperty(\"Plans\", Environment.GetEnvironmentVariable(\"PLANS\"))", "MatchingAny(LineLogLogDefinitions.CycleCompleted, LineLogLogDefinitions.ScanCompleted); use Matching when the test means only one of them")]
    [Arguments("Containing(\"completed\", StringComparison.Ordinal).Containing(\"objects\", StringComparison.Ordinal).{|LOGA007:Containing(\"plans\", StringComparison.Ordinal)|}", "Matching(LineLogLogDefinitions.CycleCompleted)")]
    [Arguments("Containing(\"objects\", StringComparison.Ordinal).Containing(\" ms\", StringComparison.Ordinal).{|LOGA007:Containing(\"Scan \", StringComparison.Ordinal)|}", "Matching(LineLogLogDefinitions.ScanCompleted)")]
    [Arguments("AtLevel(LogLevel.Error).{|LOGA007:Containing(\"failed\", StringComparison.Ordinal)|}.WithProperty(\"Operation\", \"Scan\")", "MatchingAny(LineLogLogDefinitions.Failed, LineLogLogDefinitions.StepFailed); use Matching when the test means only one of them")]
    [Arguments("AtLevel(LogLevel.Error).{|LOGA007:Containing(\"failed\", StringComparison.Ordinal)|}.WithProperty(\"Operation\", \"Scan\").WithException<TimeoutException>()", "Matching(LineLogLogDefinitions.Failed)")]
    [Arguments("{|LOGA007:Containing(\"Connection to \", StringComparison.Ordinal)|}.WithException()", "Matching(LineLogLogDefinitions.ConnectionFailed)")]
    [Arguments("{|LOGA007:Containing(\"Connection to \", StringComparison.Ordinal)|}.WithException(static exception => exception.HResult is 0)", "Matching(LineLogLogDefinitions.ConnectionFailed)")]
    [Arguments("{|LOGA007:Containing(\"Connection to \", StringComparison.Ordinal)|}.WithExceptionMessage(\"refused\", StringComparison.Ordinal)", "Matching(LineLogLogDefinitions.ConnectionFailed)")]
    [Arguments("{|LOGA007:Containing(\"Connection to \", StringComparison.Ordinal)|}.WithInnerException<TimeoutException>()", "Matching(LineLogLogDefinitions.ConnectionFailed)")]
    [Arguments("{|LOGA007:Containing(\"Connection to \", StringComparison.Ordinal)|}.WithInnerExceptionMessage(\"refused\", StringComparison.Ordinal)", "Matching(LineLogLogDefinitions.ConnectionFailed)")]
    [Arguments("{|LOGA007:Containing(\"Connection to \", StringComparison.Ordinal)|}.WithoutException()", "MatchingAny(LineLogLogDefinitions.ConnectionFailed, LineLogLogDefinitions.GaveUp); use Matching when the test means only one of them")]
    [Arguments("{|LOGA007:Containing(\"Connection to \", StringComparison.Ordinal)|}.WithProperty(text, \"a\")", "MatchingAny(LineLogLogDefinitions.ConnectionFailed, LineLogLogDefinitions.GaveUp); use Matching when the test means only one of them")]
    [Arguments("AtLevel(LogLevel.Error).{|LOGA007:ContainingAny(StringComparison.Ordinal, \"giving up\", \"failed at\")|}", "MatchingAny(LineLogLogDefinitions.GaveUp, LineLogLogDefinitions.StepFailed); use Matching when the test means only one of them")]
    [Arguments("Containing(\"completed\", StringComparison.Ordinal).{|LOGA007:ContainingAny(StringComparison.Ordinal, \"Scan \", \"plans\")|}", "MatchingAny(LineLogLogDefinitions.CycleCompleted, LineLogLogDefinitions.ScanCompleted); use Matching when the test means only one of them")]
    // Each text of a ContainingAll counts, also next to one that is in a value.
    [Arguments("{|LOGA007:Containing(\"completed\", StringComparison.Ordinal)|}.ContainingAll(StringComparison.Ordinal, \"Scan \", \"42\")", "Matching(LineLogLogDefinitions.ScanCompleted)")]
    [Arguments("ContainingAll(StringComparison.Ordinal, \"giving up\", \"db01\").{|LOGA007:Containing(\"Connection to \", StringComparison.Ordinal)|}", "Matching(LineLogLogDefinitions.GaveUp)")]
    // A parameter that the message does not use is a value of the record too.
    [Arguments("{|LOGA007:Containing(\"failed\", StringComparison.Ordinal)|}.WithProperty(\"attempt\", 2)", "Matching(LineLogLogDefinitions.UploadFailed)")]
    // The generic form parses the value, so it takes no record without the key, not even for null.
    [Arguments("{|LOGA007:Containing(\"objects\", StringComparison.Ordinal)|}.WithProperty<string>(\"Plans\", (string)null!)", "Matching(LineLogLogDefinitions.CycleCompleted)")]
    public async Task Report_CountsTheWholeCheck(string check, string definitions, CancellationToken cancellationToken)
    {
        var diagnostics = await AnalyzerHarness.VerifyAsync(Check(check), PlantReference.Value, cancellationToken);

        await Assert.That(diagnostics.Single().GetMessage(CultureInfo.InvariantCulture)).EndsWith(": match the definition with " + definitions, StringComparison.Ordinal);
    }

    /// <summary>With more than two methods the check does not say which line it means: the message gives their number and
    /// names three of them, and there is no fix, as only the author can choose.</summary>
    /// <param name="check">The marked check.</param>
    /// <param name="methods">The start of the message.</param>
    /// <param name="cancellationToken">The test's token.</param>
    [Test]
    [Arguments("{|LOGA008:Containing(\"completed\", StringComparison.Ordinal)|}", "4 log methods, among them Plant.LineLog.Completed, Plant.LineLog.CycleCompleted, Plant.LineLog.PlanCompleted")]
    [Arguments("AtLevel(LogLevel.Error).{|LOGA008:Containing(\"failed\", StringComparison.Ordinal)|}", "4 log methods, among them Plant.LineLog.ConnectionFailed, Plant.LineLog.Failed, Plant.LineLog.GaveUp")]
    [Arguments("AtAnyLevel(LogLevel.Error, LogLevel.Warning).{|LOGA008:Containing(\"failed\", StringComparison.Ordinal)|}.NotContaining(\"giving up\", StringComparison.Ordinal)", "4 log methods, among them Plant.LineLog.ConnectionFailed, Plant.LineLog.Failed, Plant.LineLog.StepFailed")]
    [Arguments("AtLevel(LogLevel.Error).{|LOGA008:Containing(\"failed\", StringComparison.Ordinal)|}.WithoutException().Because(\"it stops\")", "4 log methods, among them Plant.LineLog.ConnectionFailed, Plant.LineLog.Failed, Plant.LineLog.GaveUp")]
    [Arguments("{|LOGA008:Containing(\"failed\", StringComparison.Ordinal)|}.WithException()", "3 log methods, among them Plant.LineLog.ConnectionFailed, Plant.LineLog.Failed, Plant.LineLog.UploadFailed")]
    [Arguments("AtLeast(2).{|LOGA008:Containing(\"completed\", StringComparison.Ordinal)|}.Containing(\"Upload 5\", StringComparison.Ordinal)", "4 log methods, among them Plant.LineLog.Completed, Plant.LineLog.CycleCompleted, Plant.LineLog.PlanCompleted")]
    [Arguments("{|LOGA008:Containing(\"completed\", StringComparison.Ordinal)|}.ContainingAny(StringComparison.Ordinal, \"Upload 5\", \"Upload 6\")", "4 log methods, among them Plant.LineLog.Completed, Plant.LineLog.CycleCompleted, Plant.LineLog.PlanCompleted")]
    [Arguments("{|LOGA008:ContainingAny(StringComparison.Ordinal, \"objects\", \"giving up\")|}", "3 log methods, among them Plant.LineLog.CycleCompleted, Plant.LineLog.GaveUp, Plant.LineLog.ScanCompleted")]
    public async Task Report_ManyMethods_AsksForAChoice(string check, string methods, CancellationToken cancellationToken)
    {
        var diagnostics = await AnalyzerHarness.VerifyNoFixAsync(Check(check), PlantReference.Value, cancellationToken);

        await Assert.That(diagnostics.Single().Severity).IsEqualTo(DiagnosticSeverity.Info);
        await Assert.That(diagnostics.Single().GetMessage(CultureInfo.InvariantCulture))
            .IsEqualTo("The check fits " + methods + ": name the one the test means with Matching, or the ones with MatchingAny");
    }

    /// <summary>Silent when three or more methods have the text and another filter can say which line it is: one that the rule
    /// does not read, or one with a value that is not a constant.</summary>
    /// <param name="check">The check.</param>
    /// <param name="cancellationToken">The test's token.</param>
    [Test]
    [Arguments("Containing(\"completed\", StringComparison.Ordinal).Matching(new System.Text.RegularExpressions.Regex(\"^Scan \"))")]
    [Arguments("Containing(\"completed\", StringComparison.Ordinal).ContainingAnywhere(\"Scan completed\", StringComparison.Ordinal)")]
    [Arguments("Containing(\"completed\", StringComparison.Ordinal).WithCategory(\"Plant.ScanService\")")]
    [Arguments("Containing(\"completed\", StringComparison.Ordinal).WithScopeProperty(\"PlanId\", 7)")]
    [Arguments("Containing(\"completed\", StringComparison.Ordinal).Containing(text, StringComparison.Ordinal)")]
    [Arguments("Containing(\"completed\", StringComparison.Ordinal).NotContaining(text, StringComparison.Ordinal)")]
    [Arguments("Containing(\"completed\", StringComparison.Ordinal).NotContaining(\"Scan \", StringComparison.InvariantCulture)")]
    [Arguments("Containing(\"completed\", StringComparison.Ordinal).Containing(\": \", StringComparison.Ordinal)")]
    [Arguments("Containing(\"completed\", StringComparison.Ordinal).ContainingAny(StringComparison.Ordinal, \"Scan \", \"Nightly run\")")]
    [Arguments("Containing(\"completed\", StringComparison.Ordinal).ContainingAll(StringComparison.Ordinal, \": \", \"42\")")]
    [Arguments("Containing(\"failed\", StringComparison.Ordinal).AtLevel((LogLevel)text.Length)")]
    [Arguments("Containing(\"failed\", StringComparison.Ordinal).AtAnyLevel(LogLevel.Error, (LogLevel)text.Length)")]
    [Arguments("Containing(\"failed\", StringComparison.Ordinal).AtAnyLevel(new LogLevel[text.Length])")]
    [Arguments("Containing(\"failed\", StringComparison.Ordinal).WithProperty(text, \"a\")")]
    [Arguments("Containing(\"failed\", StringComparison.Ordinal).WithException<TimeoutException>()")]
    [Arguments("Containing(\"failed\", StringComparison.Ordinal).WithException(static exception => exception is TimeoutException)")]
    [Arguments("Containing(\"failed\", StringComparison.Ordinal).WithExceptionMessage(\"timed out\", StringComparison.Ordinal)")]
    [Arguments("Containing(\"failed\", StringComparison.Ordinal).WithInnerException<TimeoutException>()")]
    [Arguments("Containing(\"failed\", StringComparison.Ordinal).WithInnerExceptionMessage(\"timed out\", StringComparison.Ordinal)")]
    [Arguments("Containing(\"completed\", StringComparison.Ordinal).WithProperty(\"Operation\", static operation => operation is \"Scan\")")]
    // Only the lines without the key pass: here not the one of CycleCompleted, whose number is never null.
    [Arguments("Containing(\"completed\", StringComparison.Ordinal).WithProperty(\"Plans\", (string?)null)")]
    public Task Silent_ManyMethods_AnotherFilterCanTellThemApart(string check, CancellationToken cancellationToken)
        => AnalyzerHarness.VerifyAsync(Check(check), PlantReference.Value, cancellationToken);

    /// <summary>A value that each of the methods logs says nothing about the line, unless one of them logs it as another type:
    /// then the value can be one that this method never logs.</summary>
    /// <param name="check">The check, marked when it is reported.</param>
    /// <param name="stationType">The type of the value that the third method logs; the others log an <see langword="int"/>.</param>
    /// <param name="cancellationToken">The test's token.</param>
    [Test]
    [Arguments("{|LOGA008:Containing(\"moved\", StringComparison.Ordinal)|}.WithProperty(\"Station\", 7)", "int")]
    [Arguments("{|LOGA008:Containing(\"moved\", StringComparison.Ordinal)|}.WithProperty(\"Station\", static (int station) => station > 3)", "int")]
    // A line without the key passes this one, so it does not ask for the value.
    [Arguments("Containing(\"moved\", StringComparison.Ordinal).WithProperty(\"Station\", (string?)null)", "int")]
    [Arguments("Containing(\"moved\", StringComparison.Ordinal).WithProperty(\"Station\", 7)", "Guid")]
    [Arguments("Containing(\"moved\", StringComparison.Ordinal).WithProperty(\"Station\", \"A7\")", "string")]
    [Arguments("Containing(\"moved\", StringComparison.Ordinal).WithProperty(\"Station\", static (int station) => station > 3)", "string")]
    public Task ManyMethods_ValueOfAnotherType_CanTellThemApart(string check, string stationType, CancellationToken cancellationToken)
    {
        var product = AnalyzerHarness.Assembly("Plant", $$"""
            using System;
            using Microsoft.Extensions.Logging;

            [assembly: System.Runtime.CompilerServices.InternalsVisibleTo("Snippet")]

            namespace Plant
            {
                internal static class LineLog
                {
                    [LoggerMessage(EventId = 1, Level = LogLevel.Information, Message = "Box moved to {Station}")]
                    internal static void BoxMoved(ILogger logger, int station) { }

                    [LoggerMessage(EventId = 2, Level = LogLevel.Information, Message = "Pallet moved to {Station}")]
                    internal static void PalletMoved(ILogger logger, int station) { }

                    [LoggerMessage(EventId = 3, Level = LogLevel.Information, Message = "Robot moved to {Station}")]
                    internal static void RobotMoved(ILogger logger, {{stationType}} station) { }
                }
            }
            """);

        return AnalyzerHarness.VerifyAsync(Check(check), [product], cancellationToken);
    }

    /// <summary>Methods that get no definition, here three overloads, cannot be named, so there is nothing to choose
    /// from.</summary>
    /// <param name="cancellationToken">The test's token.</param>
    [Test]
    public Task Silent_ManyMethodsWithoutDefinition(CancellationToken cancellationToken)
    {
        var product = AnalyzerHarness.Assembly("Plant", PlantSource
            .Replace("void CycleCompleted(", "void Completed(", StringComparison.Ordinal)
            .Replace("void ScanCompleted(", "void Completed(", StringComparison.Ordinal));

        return AnalyzerHarness.VerifyAsync(Check("Containing(\"completed\", StringComparison.Ordinal)"), [product], cancellationToken);
    }

    /// <summary>Without an opt-in for the product the message asks for it, as that of <c>LOGA007</c> does.</summary>
    /// <param name="cancellationToken">The test's token.</param>
    [Test]
    public async Task Report_ManyMethods_AsksForTheOptIn(CancellationToken cancellationToken)
    {
        var source = Check("{|LOGA008:Containing(\"completed\", StringComparison.Ordinal)|}").Replace(OptIn, string.Empty, StringComparison.Ordinal);

        var diagnostics = await AnalyzerHarness.VerifyNoFixAsync(source, PlantReference.Value, cancellationToken);

        await Assert.That(diagnostics.Single().GetMessage(CultureInfo.InvariantCulture))
            .EndsWith("or the ones with MatchingAny, after a GenerateLogDefinitions attribute for assembly 'Plant'", StringComparison.Ordinal);
    }

    /// <summary>Silent when an extension member of the test goes on with the assertion: it can add a count that admits
    /// zero.</summary>
    /// <param name="member">The use of the member.</param>
    /// <param name="cancellationToken">The test's token.</param>
    [Test]
    [Arguments("NotAtAll()")]
    [Arguments("Absent")]
    [Arguments("FromPlanner()")]
    [Arguments("Planner")]
    [Arguments("Because(\"it runs\").NoneAsync()")]
    public Task Silent_ExtensionMemberOfTheTest(string member, CancellationToken cancellationToken)
        => AnalyzerHarness.VerifyAsync(
            Check("Containing(\"Plan \", StringComparison.Ordinal)." + member) + """

                public static class Counts
                {
                    extension(HasLoggedAssertion assertion)
                    {
                        public HasLoggedAssertion NotAtAll() => assertion.Never();

                        public HasLoggedAssertion Absent => assertion.Never();
                    }

                    extension<TSelf>(LogAssertionBase<TSelf> assertion)
                        where TSelf : LogAssertionBase<TSelf>
                    {
                        public TSelf FromPlanner() => assertion.WithEventId(2);

                        public TSelf Planner => assertion.WithEventId(2);
                    }

                    extension(TUnit.Assertions.Core.Assertion<Microsoft.Extensions.Logging.Testing.FakeLogCollector> assertion)
                    {
                        public async System.Threading.Tasks.Task NoneAsync() => await ((HasLoggedAssertion)assertion).Never();
                    }
                }
                """,
            PlantReference.Value,
            cancellationToken);

    /// <summary>Silent when the methods are of two products that have a class of the same name: with an opt-in for both,
    /// neither gets its definitions, so there is no choice to make.</summary>
    /// <param name="cancellationToken">The test's token.</param>
    [Test]
    public Task Silent_ManyMethodsOfRivals(CancellationToken cancellationToken)
    {
        var source = Check("Containing(\"completed\", StringComparison.Ordinal)").Replace(OptIn, string.Empty, StringComparison.Ordinal);
        MetadataReference[] products = [AnalyzerHarness.Assembly("Plant", PlantSource), AnalyzerHarness.Assembly("Warehouse", PlantSource)];

        return AnalyzerHarness.VerifyAsync(source, products, cancellationToken);
    }

    /// <summary>A product without definitions, here one whose class has the name of an opted-in one, does not take away the
    /// choice between the definitions that are there.</summary>
    /// <param name="cancellationToken">The test's token.</param>
    [Test]
    public async Task Report_ManyMethods_NextToOneWithoutDefinitions(CancellationToken cancellationToken)
    {
        MetadataReference[] products =
        [
            AnalyzerHarness.Assembly("Plant", PlantSource + " namespace Plant { internal sealed class Machine { } }"),
            AnalyzerHarness.Assembly("Warehouse", PlantSource
                .Replace("{Operation} completed", "{Operation} is completed", StringComparison.Ordinal)
                .Replace("Plan {PlanId} completed", "Plan {PlanId} is done", StringComparison.Ordinal)
                .Replace("Cycle completed", "Cycle done", StringComparison.Ordinal)
                .Replace("Scan completed", "Scan done", StringComparison.Ordinal)),
        ];

        // Both products have the type LineLog, so the opt-in names another one.
        var source = Check("{|LOGA008:Containing(\"completed\", StringComparison.Ordinal)|}").Replace("typeof(Plant.LineLog)", "typeof(Plant.Machine)", StringComparison.Ordinal);

        var diagnostics = await AnalyzerHarness.VerifyNoFixAsync(source, products, cancellationToken);

        await Assert.That(diagnostics.Single().GetMessage(CultureInfo.InvariantCulture)).IsEqualTo(
            "The check fits 5 log methods, among them Plant.LineLog.Completed, Plant.LineLog.CycleCompleted, Plant.LineLog.PlanCompleted"
            + ": name the one the test means with Matching, or the ones with MatchingAny");
    }

    /// <summary>Silent when the rest of the check leaves out every method with the text: another source logs the line, or a
    /// value has one of the texts.</summary>
    /// <param name="check">The check.</param>
    /// <param name="cancellationToken">The test's token.</param>
    [Test]
    [Arguments("Containing(\"completed\", StringComparison.Ordinal).WithProperty(\"Batch\", 7)")]
    [Arguments("Containing(\"giving up\", StringComparison.Ordinal).WithException()")]
    [Arguments("Containing(\"completed\", StringComparison.Ordinal).AtLevel(LogLevel.Error)")]
    [Arguments("Containing(\" failed\", StringComparison.Ordinal).Containing(\"Scan \", StringComparison.Ordinal)")]
    [Arguments("Containing(\" failed\", StringComparison.Ordinal).ContainingAll(StringComparison.Ordinal, \"Scan \", \"42\")")]
    // The second text is in the template of a method that the rest leaves out, so it is there for a value of another line.
    [Arguments("Containing(\"completed\", StringComparison.Ordinal).ContainingAny(StringComparison.Ordinal, \"Scan \", \"Upload \")")]
    [Arguments("AtLevel(LogLevel.Information).ContainingAny(StringComparison.Ordinal, \"objects\", \"giving up\")")]
    // The second text is in no template that the project sees, so it is there for a line of another source.
    [Arguments("Containing(\"Scan \", StringComparison.Ordinal).ContainingAny(StringComparison.Ordinal, \"completed\", \"timed out\")")]
    [Arguments("AtLevel(LogLevel.Information).ContainingAny(StringComparison.Ordinal, \"timed out\", \"completed\").Containing(\"Scan \", StringComparison.Ordinal)")]
    [Arguments("Containing(\"Scan \", StringComparison.Ordinal).ContainingAny(StringComparison.Ordinal, \"completed\", \"TimeoutException\")")]
    public Task Silent_NoMethodFits(string check, CancellationToken cancellationToken)
        => AnalyzerHarness.VerifyAsync(Check(check), PlantReference.Value, cancellationToken);

    /// <summary>Silent when a record without the key passes a property check and no method that fits has the key: next to a
    /// definition that check fails, as it tests nothing.</summary>
    /// <param name="check">The check.</param>
    /// <param name="cancellationToken">The test's token.</param>
    [Test]
    [Arguments("Containing(\"Connection to \", StringComparison.Ordinal).WithProperty(\"Step\", (string?)null)")]
    [Arguments("Containing(\"Connection to \", StringComparison.Ordinal).WithProperty(\"Step\", static step => step is null)")]
    [Arguments("Containing(\"Connection to \", StringComparison.Ordinal).WithProperty(\"Step\", Environment.GetEnvironmentVariable(\"STEP\"))")]
    [Arguments("Containing(\"Connection to \", StringComparison.Ordinal).WithProperty(text, (string?)null)")]
    [Arguments("Containing(\"completed\", StringComparison.Ordinal).WithProperty(\"Step\", (string?)null)")]
    [Arguments("Containing(\"will retry\", StringComparison.Ordinal).WithProperty(\"@attempt\", (string?)null)")]
    public Task Silent_NoMethodHasTheKey(string check, CancellationToken cancellationToken)
        => AnalyzerHarness.VerifyAsync(Check(check), PlantReference.Value, cancellationToken);

    /// <summary>Silent when the check names the message template itself, as <c>WithMessageTemplate</c> does.</summary>
    /// <param name="check">The check.</param>
    /// <param name="cancellationToken">The test's token.</param>
    [Test]
    [Arguments("Containing(\"giving up\", StringComparison.Ordinal).WithProperty(\"{OriginalFormat}\", \"Connection to {Host} failed, giving up\")")]
    [Arguments("Containing(\"completed\", StringComparison.Ordinal).WithProperty(\"{OriginalFormat}\", \"{Operation} completed\")")]
    [Arguments("Containing(\"completed\", StringComparison.Ordinal).WithProperty(\"{OriginalFormat}\", static template => template is \"{Operation} completed\")")]
    public Task Silent_CheckNamesTheTemplate(string check, CancellationToken cancellationToken)
        => AnalyzerHarness.VerifyAsync(Check(check), PlantReference.Value, cancellationToken);

    /// <summary>The fix matches the definition and keeps the property, and a second text that the definition covers
    /// goes.</summary>
    /// <param name="cancellationToken">The test's token.</param>
    [Test]
    public Task Fix_WholeCheck_KeepsTheValues(CancellationToken cancellationToken)
        => AnalyzerHarness.VerifyFixAsync(
            Check("{|LOGA007:Containing(\"completed\", StringComparison.Ordinal)|}.Containing(\"objects\", StringComparison.Ordinal).WithProperty(\"Plans\", 2)"),
            AnalyzerHarness.Usings.Replace("Logging.Testing;\n", "Logging.Testing;\nusing Plant;\n", StringComparison.Ordinal)
                + Check("Matching(LineLogLogDefinitions.CycleCompleted).WithProperty(\"Plans\", 2)"),
            PlantReference.Value,
            cancellationToken);

    /// <summary>A parameter whose base type is in an assembly the test project does not reference can be an exception, so a
    /// check on an exception does not leave out the method.</summary>
    /// <param name="cancellationToken">The test's token.</param>
    [Test]
    public Task Report_ExceptionOfAnUnknownAssembly_IsCounted(CancellationToken cancellationToken)
    {
        var broker = AnalyzerHarness.Assembly("Broker", "namespace Broker { public class BrokerException : System.Exception { } }");
        var product = AnalyzerHarness.Assembly(
            "Plant",
            PlantSource
                .Replace("string host) { }\n\n        [LoggerMessage(EventId = 7", "string host, LostException lost) { }\n\n        [LoggerMessage(EventId = 7", StringComparison.Ordinal)
                .Replace("internal static class LineLog", "internal sealed class LostException : Broker.BrokerException { }\n\n    internal static class LineLog", StringComparison.Ordinal),
            broker);

        return AnalyzerHarness.VerifyAsync(
            Check("{|LOGA007:Containing(\"giving up\", StringComparison.Ordinal)|}.WithException()"), [product], cancellationToken);
    }

    /// <summary>A test without nullable annotations does not show that a <see langword="string"/> has a value, so a property
    /// with one leaves out no method: a record without the key passes a check for <see langword="null"/>. A number always has
    /// a value.</summary>
    /// <param name="check">The check, marked when it is reported.</param>
    /// <param name="definitions">The definitions the message names, or none for a check that is not reported.</param>
    /// <param name="cancellationToken">The test's token.</param>
    [Test]
    [Arguments("{|LOGA007:Containing(\"objects\", StringComparison.Ordinal)|}.WithProperty(\"Plans\", text)", "MatchingAny(LineLogLogDefinitions.CycleCompleted, LineLogLogDefinitions.ScanCompleted)")]
    [Arguments("{|LOGA007:Containing(\"completed\", StringComparison.Ordinal)|}.WithProperty(\"PlanId\", count)", "Matching(LineLogLogDefinitions.PlanCompleted)")]
    [Arguments("Containing(\"completed\", StringComparison.Ordinal).WithProperty(\"Operation\", text)", null)]
    public async Task WithoutNullableAnnotations_TextCanBeNull(string check, string? definitions, CancellationToken cancellationToken)
    {
        // With the warnings alone the compiler follows the nulls it sees, but the type of a parameter says nothing.
        foreach (var directive in (string[])["#nullable disable\n", "#nullable disable annotations\n"])
        {
            var diagnostics = await AnalyzerHarness.VerifyAsync(directive + Check(check), PlantReference.Value, cancellationToken);

            if (definitions is not null)
                await Assert.That(diagnostics.Single().GetMessage(CultureInfo.InvariantCulture)).Contains("definition with " + definitions, StringComparison.Ordinal);
        }
    }

    /// <summary>A value that a conversion turns into a <see langword="string"/> can be <see langword="null"/> after it.</summary>
    /// <param name="conversion">The return type of the conversion.</param>
    /// <param name="definitions">The definitions the message names.</param>
    /// <param name="cancellationToken">The test's token.</param>
    [Test]
    [Arguments("string?", "MatchingAny(LineLogLogDefinitions.CycleCompleted, LineLogLogDefinitions.ScanCompleted)")]
    [Arguments("string", "Matching(LineLogLogDefinitions.CycleCompleted)")]
    public async Task ConvertedText_CanBeNullAsItsConversionSays(string conversion, string definitions, CancellationToken cancellationToken)
    {
        var header = $"\npublic readonly struct Header {{ public static implicit operator {conversion}(Header header) => \"2\"; }}";
        var diagnostics = await AnalyzerHarness.VerifyAsync(
            Check("{|LOGA007:Containing(\"objects\", StringComparison.Ordinal)|}.WithProperty(\"Plans\", new Header())") + header, PlantReference.Value, cancellationToken);

        await Assert.That(diagnostics.Single().GetMessage(CultureInfo.InvariantCulture)).Contains("definition with " + definitions, StringComparison.Ordinal);
    }

    /// <summary>A compiled product does not show the <c>@</c> of a parameter that is written with one, and its records can
    /// have it in the key. So a key with an <c>@</c> does not leave out a method that has the name without it.</summary>
    /// <param name="cancellationToken">The test's token.</param>
    [Test]
    public async Task Report_KeyWithAt_CountsTheMethodThatCanHaveIt(CancellationToken cancellationToken)
    {
        var product = AnalyzerHarness.Assembly("Plant", PlantSource
            .Replace("int attempt", "int @attempt", StringComparison.Ordinal)
            .Replace("failed at {Step}", "failed at {@Attempt}", StringComparison.Ordinal)
            .Replace("string step", "string attempt", StringComparison.Ordinal));

        var diagnostics = await AnalyzerHarness.VerifyAsync(
            Check("{|LOGA007:Containing(\"failed\", StringComparison.Ordinal)|}.WithProperty(\"@attempt\", 2)"), [product], cancellationToken);

        await Assert.That(diagnostics.Single().GetMessage(CultureInfo.InvariantCulture)).Contains("Matching(LineLogLogDefinitions.UploadFailed)", StringComparison.Ordinal);
    }

    /// <summary>The records of a product that the logging generator of Microsoft.Extensions.Telemetry compiled can carry keys
    /// the method does not show (<c>[LogProperties]</c>), so a property key leaves out no method there. It can say which line
    /// it is, though, so three or more methods are not reported.</summary>
    /// <param name="check">The check, marked when it is reported.</param>
    /// <param name="cancellationToken">The test's token.</param>
    [Test]
    [Arguments("{|LOGA007:Containing(\"Connection to \", StringComparison.Ordinal)|}.WithProperty(\"Step\", \"Scan\")")]
    [Arguments("Containing(\"completed\", StringComparison.Ordinal).WithProperty(\"Operation\", \"Scan\")")]
    // The key of the template is known: this check names the template itself.
    [Arguments("Containing(\"Connection to \", StringComparison.Ordinal).WithProperty(\"{OriginalFormat}\", \"Connection to {Host} failed\")")]
    public Task TelemetryProduct_KeysAreNotKnown(string check, CancellationToken cancellationToken)
    {
        var product = AnalyzerHarness.Assembly("Plant", PlantSource.Replace(
            "internal static class LineLog\n    {",
            "internal static class LineLog\n    {\n        internal static readonly Type Telemetry = typeof(LogPropertiesAttribute);\n",
            StringComparison.Ordinal));

        return AnalyzerHarness.VerifyAsync(Check(check), [product], cancellationToken);
    }

    /// <summary>In the records of a product that the generator of Microsoft.Extensions.Telemetry compiled, a value has the name
    /// that the message gives it. One that the message does not name can have another key, which the product does not show: a
    /// check on it can say which line it is, so three methods with such a value are reported only when each message names
    /// it.</summary>
    /// <param name="telemetry">Whether that generator compiled the product.</param>
    /// <param name="message">What the message of the third method says of the value.</param>
    /// <param name="check">The check, marked when it is reported.</param>
    /// <param name="cancellationToken">The test's token.</param>
    [Test]
    [Arguments(true, "of {Plan}", "{|LOGA008:Containing(\"Exported\", StringComparison.Ordinal)|}.WithProperty(\"Plan\", 2)")]
    [Arguments(true, "of { Plan }", "{|LOGA008:Containing(\"Exported\", StringComparison.Ordinal)|}.WithProperty(\"Plan\", 2)")]
    [Arguments(true, "of a plan", "Containing(\"Exported\", StringComparison.Ordinal).WithProperty(\"Plan\", 2)")]
    [Arguments(false, "of a plan", "{|LOGA008:Containing(\"Exported\", StringComparison.Ordinal)|}.WithProperty(\"Plan\", 2)")]
    public Task ManyMethods_ValueTheMessageDoesNotName_CanHaveAnotherKey(bool telemetry, string message, string check, CancellationToken cancellationToken)
    {
        var product = AnalyzerHarness.Assembly("Plant", PlantSource.Replace(
            "internal static class LineLog\n    {",
            "internal static class LineLog\n    {\n"
                + (telemetry ? "        internal static readonly Type Telemetry = typeof(LogPropertiesAttribute);\n" : "")
                + "        [LoggerMessage(901, LogLevel.Information, \"Exported {Plan} as text\")] internal static void ExportedText(ILogger logger, int Plan) { }\n"
                + "        [LoggerMessage(902, LogLevel.Information, \"Exported {Plan} as a table\")] internal static void ExportedTable(ILogger logger, int Plan) { }\n"
                + "        [LoggerMessage(903, LogLevel.Information, \"Exported a picture " + message + "\")] internal static void ExportedPicture(ILogger logger, int Plan) { }\n",
            StringComparison.Ordinal));

        return AnalyzerHarness.VerifyAsync(Check(check), [product], cancellationToken);
    }
}
