namespace Smoke.Consumer;

/// <summary>A consumer-style log definition for the contract renderer smoke test.</summary>
internal static partial class SmokeLogMessages
{
    [LoggerMessage(EventId = 7, Level = LogLevel.Information, Message = "worker {Name} ready")]
    public static partial void Ready(ILogger logger, string name);

    /// <summary>Logs a stop with a value the message does not show.</summary>
    /// <param name="logger">The logger.</param>
    /// <param name="name">The worker.</param>
    /// <param name="token">A value the template does not use.</param>
    [LoggerMessage(EventId = 8, Level = LogLevel.Information, Message = "worker {Name} stopped")]
    public static partial void Stopped(ILogger logger, string name, string token);
}
