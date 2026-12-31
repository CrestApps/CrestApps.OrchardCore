using System.Collections.Concurrent;
using Microsoft.Extensions.Logging;
using Microsoft.Extensions.Logging.Abstractions;

namespace CrestApps.OrchardCore.Commerce.IntegrationTests.Mcp;

/// <summary>
/// Keeps the warnings that the MCP server logs about the requests it runs.
/// </summary>
internal sealed class RequestLog : ILoggerProvider, ILogger
{
    private const string Category = "CrestApps.OrchardCore.AI.Mcp.Services.McpRequestScopes";

    private readonly ConcurrentQueue<string> _warnings = new();

    /// <summary>
    /// Gets the warnings, the oldest first, each with its error when it has one.
    /// </summary>
    public IReadOnlyCollection<string> Warnings => _warnings;

    /// <inheritdoc/>
    public ILogger CreateLogger(string categoryName)
        => categoryName == Category ? this : NullLogger.Instance;

    /// <inheritdoc/>
    public void Log<TState>(LogLevel logLevel, EventId eventId, TState state, Exception exception, Func<TState, Exception, string> formatter)
    {
        if (logLevel == LogLevel.Warning)
        {
            _warnings.Enqueue($"{formatter(state, exception)}{exception}");
        }
    }

    /// <inheritdoc/>
    public bool IsEnabled(LogLevel logLevel)
        => logLevel >= LogLevel.Warning;

    /// <inheritdoc/>
    public IDisposable BeginScope<TState>(TState state)
        where TState : notnull
        => null;

    /// <inheritdoc/>
    public void Dispose()
    {
    }
}
