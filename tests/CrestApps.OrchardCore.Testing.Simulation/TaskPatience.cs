namespace CrestApps.OrchardCore.Testing.Simulation;

/// <summary>
/// Waits for something that may never happen.
/// </summary>
public static class TaskPatience
{
    /// <summary>
    /// Waits until a task has ended, in whatever way, but not for longer than the given time.
    /// </summary>
    /// <param name="task">The task.</param>
    /// <param name="wait">The longest to wait.</param>
    /// <param name="clock">The clock to wait by. Real time when left out.</param>
    /// <param name="cancellationToken">The cancellation token.</param>
    /// <returns><see langword="true"/> when the task has ended.</returns>
    public static async Task<bool> EndsWithinAsync(this Task task, TimeSpan wait, TimeProvider clock = null, CancellationToken cancellationToken = default)
    {
        ArgumentNullException.ThrowIfNull(task);

        if (task.IsCompleted)
        {
            return true;
        }

        try
        {
            await Task.WhenAny(task).WaitAsync(wait, clock ?? TimeProvider.System, cancellationToken);

            return true;
        }
        catch (TimeoutException)
        {
            return task.IsCompleted;
        }
    }
}
