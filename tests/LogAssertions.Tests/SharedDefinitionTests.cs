using System;
using System.Globalization;
using System.Linq;
using System.Threading;
using System.Threading.Tasks;
using LogAssertions.Generator;
using Microsoft.CodeAnalysis;

namespace LogAssertions.Tests;

/// <summary>
/// Unit tests of <see cref="LogDefinitionGenerator"/> for a test project that references a test-utilities assembly with
/// generated classes for the same product (LOGA006): which classes it uses from there, which it generates itself, and
/// which clash (LOGA004).
/// </summary>
[Category("Generator")]
[Timeout(60_000)]
internal sealed class SharedDefinitionTests
{
    /// <summary>The opt-in every assembly of these tests has.</summary>
    private const string OptIn = "[assembly: LogAssertions.GenerateLogDefinitions(typeof(Shop.OrderLog))]\n";

    /// <summary>The attribute with which the test utilities show their internals to the test project.</summary>
    private const string Friend = "[assembly: System.Runtime.CompilerServices.InternalsVisibleTo(\"Consumer\")]\n";

    /// <summary>Verifies a test project uses the classes of the utilities: it generates none, code that names them
    /// compiles, and one LOGA006 at the opt-in attribute says so.</summary>
    /// <param name="cancellationToken">The test cancellation token.</param>
    [Test]
    public async Task ClassesOfAReferencedTestAssemblyAreUsedAsync(CancellationToken cancellationToken)
    {
        var product = Product("Shop", "Utilities", "Consumer");
        var utilities = GeneratorHarness.TestAssembly("Utilities", OptIn + Friend, product);
        const string source = OptIn + "internal static class Uses { internal static object[] All => [Shop.OrderLogLogDefinitions.Shipped, Shop.CartLogLogDefinitions.Emptied]; }";
        var run = GeneratorHarness.Run(GeneratorHarness.Consumer(source, product, utilities), cancellationToken);

        await Assert.That(run.Errors).IsEmpty();
        await Assert.That(run.Sources).IsEmpty();
        await Assert.That(Messages(run)).IsEquivalentTo(
            ["LOGA006 Assembly 'Utilities' already generates the log definitions of every type of assembly 'Shop', so this project uses those and generates none of its own for them"]);
        await Assert.That(run.Diagnostics[0].Severity).IsEqualTo(DiagnosticSeverity.Info);
        await Assert.That(source.Substring(run.Diagnostics[0].Location.SourceSpan.Start, run.Diagnostics[0].Location.SourceSpan.Length))
            .StartsWith("LogAssertions.GenerateLogDefinitions(", StringComparison.Ordinal);
    }

    /// <summary>Verifies the test project generates the classes the utilities do not have: the ones of types only the test
    /// project sees.</summary>
    /// <param name="cancellationToken">The test cancellation token.</param>
    [Test]
    public async Task ClassesTheReferencedAssemblyLacksAreGeneratedAsync(CancellationToken cancellationToken)
    {
        var product = Product("Shop", "Consumer");
        var utilities = GeneratorHarness.TestAssembly("Utilities", OptIn + Friend, product);
        var run = GeneratorHarness.Run(GeneratorHarness.Consumer(OptIn, product, utilities), cancellationToken);

        await Assert.That(run.Errors).IsEmpty();
        await Assert.That(run.Sources.Values.Single()).Contains("class CartLogLogDefinitions", StringComparison.Ordinal);
        await Assert.That(Messages(run)).IsEquivalentTo(
            ["LOGA006 Assembly 'Utilities' already generates the log definitions of 1 of the 2 types of assembly 'Shop', so this project uses those and generates none of its own for them"]);
    }

    /// <summary>Verifies one LOGA006 per product assembly and test assembly: two utilities with a class each, and one
    /// that has the classes of a second product.</summary>
    /// <param name="cancellationToken">The test cancellation token.</param>
    [Test]
    public async Task EachPairOfAssembliesIsReportedOnceAsync(CancellationToken cancellationToken)
    {
        const string stockOptIn = "[assembly: LogAssertions.GenerateLogDefinitions(typeof(Stock.StockLog))]\n";
        var shop = Product("Shop", "Consumer");
        var stock = GeneratorHarness.Product("Stock", "namespace Stock { public static class StockLog { " + Method("Counted", "public") + " } }");
        var utilities = GeneratorHarness.TestAssembly("Utilities", OptIn + stockOptIn + Friend, shop, stock);
        var run = GeneratorHarness.Run(GeneratorHarness.Consumer(OptIn + stockOptIn, shop, stock, utilities), cancellationToken);

        await Assert.That(run.Errors).IsEmpty();
        await Assert.That(Messages(run).Select(static message => message[..message.IndexOf(", so", StringComparison.Ordinal)])).IsEquivalentTo(
        [
            "LOGA006 Assembly 'Utilities' already generates the log definitions of 1 of the 2 types of assembly 'Shop'",
            "LOGA006 Assembly 'Utilities' already generates the log definitions of every type of assembly 'Stock'",
        ]);
    }

    /// <summary>Verifies classes the utilities keep to themselves do not count: the test project generates its own.</summary>
    /// <param name="cancellationToken">The test cancellation token.</param>
    [Test]
    public async Task HiddenClassesDoNotCountAsync(CancellationToken cancellationToken)
    {
        var product = Product("Shop", "Utilities", "Consumer");
        var utilities = GeneratorHarness.TestAssembly("Utilities", OptIn, product);
        var run = GeneratorHarness.Run(GeneratorHarness.Consumer(OptIn, product, utilities), cancellationToken);

        await Assert.That(run.Errors).IsEmpty();
        await Assert.That(run.Diagnostics).IsEmpty();
        await Assert.That(run.Sources.Count).IsEqualTo(2);
    }

    /// <summary>Verifies LOGA004, as for any taken name, where a class of the same name does not serve: it has no
    /// definition for a method only the test project sees; two references have the class, so its name is ambiguous; or a class
    /// the generator did not write has the name, in an assembly that opts in nothing or in one that does, with other fields or
    /// with fields that only look like definitions.</summary>
    /// <param name="scenario">What has the class.</param>
    /// <param name="cancellationToken">The test cancellation token.</param>
    [Test]
    [Arguments("a class without a method")]
    [Arguments("two classes")]
    [Arguments("a class of an assembly without the opt-in")]
    [Arguments("a class with other fields")]
    [Arguments("a class with a field like a definition")]
    public async Task ClassThatDoesNotServeReportsLoga004Async(string scenario, CancellationToken cancellationToken)
    {
        const string ownClass = "namespace Shop {{ public static class OrderLogLogDefinitions {{ public static readonly {0} Shipped = null!; }} }}";
        var product = GeneratorHarness.Product(
            "Shop",
            Friend + "namespace Shop { public static class OrderLog { " + Method("Shipped", "public")
                + (scenario is "a class without a method" ? Method("Packed", "internal") : "") + " } }");
        MetadataReference[] references = scenario switch
        {
            "a class without a method" => [GeneratorHarness.TestAssembly("Utilities", OptIn + Friend, product)],
            "two classes" => [GeneratorHarness.TestAssembly("Utilities", OptIn + Friend, product), GeneratorHarness.TestAssembly("More", OptIn + Friend, product)],
            "a class of an assembly without the opt-in" =>
                [GeneratorHarness.Product("Library", string.Format(CultureInfo.InvariantCulture, ownClass, "LogAssertions.LogDefinition"))],
            "a class with other fields" => [GeneratorHarness.TestAssembly("Utilities", OptIn + string.Format(CultureInfo.InvariantCulture, ownClass, "string"), product)],
            _ =>
            [
                GeneratorHarness.TestAssembly(
                    "Utilities",
                    OptIn + string.Format(CultureInfo.InvariantCulture, ownClass, "LogAssertions.LogDefinition").Replace("public static readonly", "[System.Obsolete(\"" + VersionOf(product, cancellationToken) + "\")] public static readonly", StringComparison.Ordinal),
                    product),
            ],
        };
        var run = GeneratorHarness.Run(GeneratorHarness.Consumer(OptIn, [product, .. references]), cancellationToken);

        await Assert.That(run.Errors).IsEmpty();
        await Assert.That(run.Sources).IsEmpty();
        await Assert.That(Messages(run)).IsEquivalentTo(
            ["LOGA004 The generated name 'Shop.OrderLogLogDefinitions' is already taken, so no log definitions are generated for 'Shop.OrderLog'"]);

        // The version of the only definition the generator writes for a product.
        static string VersionOf(MetadataReference product, CancellationToken cancellationToken)
            => GeneratorHarness.Run(GeneratorHarness.Consumer(OptIn, product), cancellationToken).Sources.Values.Single().Split("\"LogAssertions.Generator\", \"")[1][..8];
    }

    /// <summary>Verifies the class of utilities that were built against another build of the product, with the same assembly
    /// identity, does not serve when a method logs something else now: its definition would not match the records. LOGA004
    /// says so. It serves when the method is the same.</summary>
    /// <param name="attribute">The method's attribute in the build the utilities were built against.</param>
    /// <param name="parameters">Its parameters there.</param>
    /// <param name="serves">Whether the class serves.</param>
    /// <param name="cancellationToken">The test cancellation token.</param>
    [Test]
    [Arguments("EventId = 1, Level = LogLevel.Information, Message = \"Shipped {Id}\"", "int id", true)]
    [Arguments("EventId = 2, Level = LogLevel.Information, Message = \"Shipped {Id}\"", "int id", false)]
    [Arguments("EventId = 1, EventName = \"Sent\", Level = LogLevel.Information, Message = \"Shipped {Id}\"", "int id", false)]
    [Arguments("EventId = 1, Level = LogLevel.Warning, Message = \"Shipped {Id}\"", "int id", false)]
    [Arguments("EventId = 1, Message = \"Shipped {Id}\"", "int id, LogLevel level", false)]
    [Arguments("EventId = 1, Level = LogLevel.Information, Message = \"Sent {Id}\"", "int id", false)]
    [Arguments("EventId = 1, Level = LogLevel.Information, Message = \"Shipped {Id}\"", "int id, int count", false)]
    public async Task ClassOfAnotherBuildServesOnlyTheSameMethodAsync(string attribute, string parameters, bool serves, CancellationToken cancellationToken)
    {
        var utilities = GeneratorHarness.TestAssembly("Utilities", OptIn + Friend, Build(attribute, parameters));
        var run = GeneratorHarness.Run(
            GeneratorHarness.Consumer(OptIn, Build("EventId = 1, Level = LogLevel.Information, Message = \"Shipped {Id}\"", "int id"), utilities), cancellationToken);

        await Assert.That(run.Errors).IsEmpty();
        await Assert.That(run.Sources).IsEmpty();
        await Assert.That(run.Diagnostics.Single().Id).IsEqualTo(serves ? "LOGA006" : "LOGA004");

        static MetadataReference Build(string attribute, string parameters) => GeneratorHarness.Product(
            "Shop",
            "using Microsoft.Extensions.Logging; namespace Shop { public static class OrderLog { [LoggerMessage(" + attribute
                + ")] public static void Shipped(ILogger logger, " + parameters + ") { } } }");
    }

    /// <summary>Verifies a class with a definition that the test project would not generate does not serve, as its
    /// <c>All</c> list has that definition too: of a method the product no longer has, of one that only the utilities see, or
    /// of such a one named <c>All</c>, whose class has no list. LOGA004 says so.</summary>
    /// <param name="method">The method.</param>
    /// <param name="accessibility">Its accessibility.</param>
    /// <param name="inProduct">Whether the product still has it.</param>
    /// <param name="cancellationToken">The test cancellation token.</param>
    [Test]
    [Arguments("Packed", "public", false)]
    [Arguments("Packed", "internal", true)]
    [Arguments("All", "internal", true)]
    public async Task ClassWithOneMoreMethodDoesNotServeAsync(string method, string accessibility, bool inProduct, CancellationToken cancellationToken)
    {
        var utilities = GeneratorHarness.TestAssembly("Utilities", OptIn + Friend, Build(Method(method, accessibility)));
        var run = GeneratorHarness.Run(GeneratorHarness.Consumer(OptIn, Build(inProduct ? Method(method, accessibility) : ""), utilities), cancellationToken);

        await Assert.That(run.Errors).IsEmpty();
        await Assert.That(run.Sources).IsEmpty();
        await Assert.That(run.Diagnostics.Single().Id).IsEqualTo("LOGA004");

        static MetadataReference Build(string more) => GeneratorHarness.Product(
            "Shop",
            Friend.Replace("Consumer", "Utilities", StringComparison.Ordinal)
                + "namespace Shop { public static class OrderLog { " + Method("Shipped", "public") + more + " } }");
    }

    /// <summary>Verifies the class serves when the utilities generated it for the same type in another assembly, such as one
    /// that has moved: its definitions match the records all the same.</summary>
    /// <param name="cancellationToken">The test cancellation token.</param>
    [Test]
    public async Task ClassOfTheSameTypeInAnotherAssemblyServesAsync(CancellationToken cancellationToken)
    {
        var utilities = GeneratorHarness.TestAssembly("Utilities", OptIn + Friend, Product("Shop.Old"));
        var run = GeneratorHarness.Run(GeneratorHarness.Consumer(OptIn, Product("Shop"), utilities), cancellationToken);

        await Assert.That(run.Errors).IsEmpty();
        await Assert.That(run.Sources).IsEmpty();
        await Assert.That(Messages(run)).IsEquivalentTo(
            ["LOGA006 Assembly 'Utilities' already generates the log definitions of every type of assembly 'Shop', so this project uses those and generates none of its own for them"]);
    }

    /// <summary>Verifies a class without a list serves when the test project sees the method named <c>All</c> too: it would
    /// generate no list either.</summary>
    /// <param name="cancellationToken">The test cancellation token.</param>
    [Test]
    public async Task ClassWithoutAListServesWhereNoneIsExpectedAsync(CancellationToken cancellationToken)
    {
        var product = GeneratorHarness.Product("Shop", "namespace Shop { public static class OrderLog { " + Method("Shipped", "public") + Method("All", "public") + " } }");
        var utilities = GeneratorHarness.TestAssembly("Utilities", OptIn + Friend, product);
        var run = GeneratorHarness.Run(GeneratorHarness.Consumer(OptIn, product, utilities), cancellationToken);

        await Assert.That(run.Errors).IsEmpty();
        await Assert.That(run.Sources).IsEmpty();
        await Assert.That(run.Diagnostics.Single().Id).IsEqualTo("LOGA006");
    }

    /// <summary>Compiles a product with a public type and an internal one, each with a log method.</summary>
    /// <param name="name">The assembly name.</param>
    /// <param name="friends">The assemblies that see the internal type.</param>
    /// <returns>The metadata reference.</returns>
    private static MetadataReference Product(string name, params string[] friends)
        => GeneratorHarness.Product(
            name,
            string.Concat(friends.Select(static friend => "[assembly: System.Runtime.CompilerServices.InternalsVisibleTo(\"" + friend + "\")]\n"))
                + "namespace Shop { public static class OrderLog { " + Method("Shipped", "public") + " } "
                + "internal static class CartLog { " + Method("Emptied", "internal") + " } }");

    /// <summary>Writes a log method.</summary>
    /// <param name="name">The method name.</param>
    /// <param name="accessibility">Its accessibility.</param>
    /// <returns>The source.</returns>
    private static string Method(string name, string accessibility)
        => "[Microsoft.Extensions.Logging.LoggerMessage(EventId = 1, Level = Microsoft.Extensions.Logging.LogLevel.Information, Message = \"" + name + "\")] "
            + accessibility + " static void " + name + "(Microsoft.Extensions.Logging.ILogger logger) { } ";

    /// <summary>Returns the diagnostics of a run as text.</summary>
    /// <param name="run">The run.</param>
    /// <returns>The ID and message of each.</returns>
    private static string[] Messages(GeneratorRun run)
        => [.. run.Diagnostics.Select(static diagnostic => diagnostic.Id + " " + diagnostic.GetMessage(CultureInfo.InvariantCulture))];
}
