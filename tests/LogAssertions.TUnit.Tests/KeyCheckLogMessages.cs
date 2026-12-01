using Microsoft.Extensions.Logging;

namespace LogAssertions.TUnit.Tests;

/// <summary>A method compiled by Microsoft.Extensions.Telemetry's generator, whose records carry different keys.</summary>
internal static partial class KeyCheckLogMessages
{
    /// <summary>Logs a placed order as its properties, leaving out those that are <see langword="null"/>.</summary>
    /// <param name="logger">The logger.</param>
    /// <param name="order">The order.</param>
    [LoggerMessage(EventId = 700, Level = LogLevel.Information, Message = "Order placed")]
    public static partial void Placed(ILogger logger, [LogProperties(SkipNullProperties = true)] PlacedOrder order);
}
