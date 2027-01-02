using System.Collections.Concurrent;
using Microsoft.Extensions.Logging;

namespace CrestApps.OrchardCore.ContactCenter.Simulation;

/// <summary>
/// Keeps the errors the site logs. A run without faults that logs one is worth a look even when nothing went wrong.
/// </summary>
public sealed class SiteErrors : ILoggerProvider
{
    /// <summary>
    /// The environment variable with the lowest level to write into the trace, to find out why the application did something.
    /// </summary>
    public const string LevelVariable = "CRESTAPPS_SIMULATION_LOG";

    private readonly ConcurrentQueue<string> _entries = new();

    /// <summary>
    /// Gets the lowest level that is kept.
    /// </summary>
    public static LogLevel Level { get; } = Enum.TryParse<LogLevel>(Environment.GetEnvironmentVariable(LevelVariable), out var level) ? level : LogLevel.Error;

    /// <summary>
    /// Takes what was logged since the last time.
    /// </summary>
    /// <returns>The errors, in order.</returns>
    public IReadOnlyList<string> Take()
    {
        var entries = new List<string>();

        while (_entries.TryDequeue(out var entry))
        {
            entries.Add(entry);
        }

        return entries;
    }

    /// <inheritdoc/>
    public ILogger CreateLogger(string categoryName)
        => new ErrorLogger(this, categoryName);

    /// <inheritdoc/>
    public void Dispose()
    {
    }

    private sealed class ErrorLogger(SiteErrors owner, string category) : ILogger
    {
        public IDisposable BeginScope<TState>(TState state)
            where TState : notnull
            => null;

        public bool IsEnabled(LogLevel logLevel)
            => logLevel >= Level && logLevel != LogLevel.None;

        public void Log<TState>(LogLevel logLevel, EventId eventId, TState state, Exception exception, Func<TState, Exception, string> formatter)
        {
            if (IsEnabled(logLevel))
            {
                owner._entries.Enqueue(exception is null ? $"{logLevel} {category.Split('.')[^1]}: {formatter(state, exception)}" : $"{logLevel} {category.Split('.')[^1]}: {formatter(state, exception)}\n{exception}");
            }
        }
    }
}
