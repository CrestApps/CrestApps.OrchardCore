namespace CrestApps.OrchardCore.Testing;

/// <summary>
/// Makes callers that race overlap: each one waits where the race is until all of them have arrived. Code that serializes
/// them, as it should, never lets them all arrive at once, so a caller waits only for a short time and then goes on.
/// </summary>
public sealed class RaceWindow
{
    private readonly TaskCompletionSource _everyoneArrived = new(TaskCreationOptions.RunContinuationsAsynchronously);
    private readonly TimeSpan _longestWait;

    private int _missing;

    /// <summary>
    /// Initializes a new instance of the <see cref="RaceWindow"/> class.
    /// </summary>
    /// <param name="callers">How many callers race.</param>
    /// <param name="longestWait">How long a caller waits for the others.</param>
    public RaceWindow(int callers, TimeSpan longestWait)
    {
        ArgumentOutOfRangeException.ThrowIfNegativeOrZero(callers);

        _missing = callers;
        _longestWait = longestWait;
    }

    /// <summary>
    /// Waits for the other callers, or until the longest wait is over. Once all have arrived, nobody waits anymore.
    /// </summary>
    /// <param name="cancellationToken">The cancellation token.</param>
    /// <returns>A task.</returns>
    public async Task ArriveAsync(CancellationToken cancellationToken = default)
    {
        if (Interlocked.Decrement(ref _missing) <= 0)
        {
            _everyoneArrived.TrySetResult();
        }

        try
        {
            await _everyoneArrived.Task.WaitAsync(_longestWait, cancellationToken);
        }
        catch (TimeoutException)
        {
            // The others wait for this caller to finish, which is what the code under test should make them do.
        }
    }
}
