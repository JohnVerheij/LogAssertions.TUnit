[assembly: GenerateLogDefinitions(typeof(Smoke.Consumer.SmokeLogMessages))]

namespace Smoke.Consumer;

/// <summary>
/// Pins the 0.17.0 log-definition generator for an external consumer: it ships inside the LogAssertions package, reaches
/// a project that references only LogAssertions.TUnit, and its definitions match the records they describe. The Native
/// AOT gate compiles and runs this ahead of time.
/// </summary>
[Category("ConsumerSurface")]
[Timeout(10_000)]
internal sealed class GeneratedDefinitionSmokeTests
{
    /// <summary>The generated definition of <see cref="SmokeLogMessages.Ready"/> carries the attribute's identity and
    /// matches the record.</summary>
    /// <param name="cancellationToken">The test cancellation token.</param>
    [Test]
    public async Task GeneratedDefinitionMatchesItsRecordAsync(CancellationToken cancellationToken)
    {
        cancellationToken.ThrowIfCancellationRequested();
        using var logs = LogCollectorBuilder.Create();
        var logger = logs.CreateLogger("Worker");
        SmokeLogMessages.Ready(logger, "w1");

        await Assert.That(SmokeLogMessagesLogDefinitions.Ready.Id.Id).IsEqualTo(7);
        await Assert.That(SmokeLogMessagesLogDefinitions.Ready.Id.Name).IsEqualTo(nameof(SmokeLogMessages.Ready));
        await Assert.That(logs.Collector).HasLogged().Matching(SmokeLogMessagesLogDefinitions.Ready).Once();
    }

    /// <summary>The 0.18.0 surface for an external consumer: the generated class lists its definitions in <c>All</c>, a
    /// <c>WithProperty</c> key none of the records of a definition with a fixed key set carries fails while the
    /// definitions of a product compiled by Microsoft.Extensions.Telemetry are not checked, and <c>ContainingAnywhere</c>
    /// finds a value the message does not show.</summary>
    /// <param name="cancellationToken">The test cancellation token.</param>
    [Test]
    public async Task GeneratedListKeyCheckAndContainingAnywhereAsync(CancellationToken cancellationToken)
    {
        cancellationToken.ThrowIfCancellationRequested();
        using var logs = LogCollectorBuilder.Create();
        var logger = logs.CreateLogger("Worker");
        SmokeLogMessages.Ready(logger, "w1");
        SmokeLogMessages.Stopped(logger, "w1", "s3cr3t");

        await Assert.That(SmokeLogMessagesLogDefinitions.All.Count).IsEqualTo(2);
        await Assert.That(SmokeLogMessagesLogDefinitions.All[0]).IsSameReferenceAs(SmokeLogMessagesLogDefinitions.Ready);
        await Assert.That(logs.Collector).HasLogged().Matching(SmokeLogMessagesLogDefinitions.Stopped).WithProperty("token", "s3cr3t").Once();

        // This project's own [LoggerMessage] methods are compiled by the logging generator of Microsoft.Extensions.Telemetry,
        // which Microsoft.Extensions.Diagnostics.Testing brings in: their records can carry different keys, so neither
        // the generated nor a captured definition is checked.
        var ready = LogDefinition.Capture(static log => SmokeLogMessages.Ready(log, "x"));
        await Assert.That(logs.Collector).HasNotLogged().Matching(SmokeLogMessagesLogDefinitions.Ready).WithProperty("token", "s3cr3t");
        await Assert.That(logs.Collector).HasNotLogged().Matching(ready).WithProperty("token", "s3cr3t");

        // A definition created with its names has records that share their keys: with a record of it in the collector,
        // a key none of them carries fails.
        var fixedKeys = LogDefinition.Create(ready.Id, ready.Level, ready.Template, ready.PlaceholderNames);
        await Assert.That(async () => await Assert.That(logs.Collector).HasNotLogged().Matching(fixedKeys).WithProperty("token", "s3cr3t"))
            .Throws<TUnit.Assertions.Exceptions.AssertionException>();
        await Assert.That(logs.Collector).HasNotLogged().Containing("s3cr3t", StringComparison.Ordinal);
        await Assert.That(logs.Collector).HasLogged().ContainingAnywhere("s3cr3t", StringComparison.Ordinal).Once();
    }
}
