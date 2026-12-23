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
    /// definition for a method only the test project sees; two references have the class, so its name is ambiguous; or a
    /// class the generator did not write has the name, in an assembly that opts in nothing or in one that does.</summary>
    /// <param name="scenario">What has the class.</param>
    /// <param name="cancellationToken">The test cancellation token.</param>
    [Test]
    [Arguments("a class without a method")]
    [Arguments("two classes")]
    [Arguments("a class of an assembly without the opt-in")]
    [Arguments("a class with other fields")]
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
            _ => [GeneratorHarness.TestAssembly("Utilities", OptIn + string.Format(CultureInfo.InvariantCulture, ownClass, "string"), product)],
        };
        var run = GeneratorHarness.Run(GeneratorHarness.Consumer(OptIn, [product, .. references]), cancellationToken);

        await Assert.That(run.Errors).IsEmpty();
        await Assert.That(run.Sources).IsEmpty();
        await Assert.That(Messages(run)).IsEquivalentTo(
            ["LOGA004 The generated name 'Shop.OrderLogLogDefinitions' is already taken, so no log definitions are generated for 'Shop.OrderLog'"]);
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
