using System.Collections.Concurrent;

namespace CrestApps.OrchardCore.Commerce.IntegrationTests.Mcp;

/// <summary>
/// What a test and the tool it calls tell each other, by name, so neither has to guess how long the other takes.
/// </summary>
internal sealed class ToolSignals
{
    private static readonly TimeSpan _timeout = TimeSpan.FromSeconds(30);

    private readonly ConcurrentDictionary<string, TaskCompletionSource> _signals = new(StringComparer.Ordinal);

    /// <summary>
    /// Gives a signal.
    /// </summary>
    /// <param name="name">The name of the signal.</param>
    public void Set(string name)
        => Get(name).TrySetResult();

    /// <summary>
    /// Determines whether a signal was given.
    /// </summary>
    /// <param name="name">The name of the signal.</param>
    /// <returns><see langword="true"/> when it was.</returns>
    public bool IsSet(string name)
        => _signals.TryGetValue(name, out var signal) && signal.Task.IsCompleted;

    /// <summary>
    /// Waits until a signal is given, now or earlier.
    /// </summary>
    /// <param name="name">The name of the signal.</param>
    /// <returns>A task.</returns>
    public Task WaitForAsync(string name)
        => Get(name).Task.WaitAsync(_timeout);

    private TaskCompletionSource Get(string name)
        => _signals.GetOrAdd(name, _ => new TaskCompletionSource(TaskCreationOptions.RunContinuationsAsynchronously));
}
