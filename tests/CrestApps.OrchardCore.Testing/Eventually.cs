namespace CrestApps.OrchardCore.Testing;

/// <summary>
/// Waits for something a site does on its own, after it has answered: a webhook handled in the background, a mailbox read
/// by a background task, an agent taken offline once their connection closed. A test that can await the signal itself
/// should do that instead.
/// </summary>
public static class Eventually
{
    /// <summary>
    /// Reads a value until it is the one the test waits for, or until the time is up.
    /// </summary>
    /// <typeparam name="T">The type of the value.</typeparam>
    /// <param name="read">Reads the value.</param>
    /// <param name="isExpected">Whether the value is the one waited for.</param>
    /// <param name="timeout">How long to wait, or <see langword="null"/> for 30 seconds.</param>
    /// <param name="interval">How long to leave between two reads, or <see langword="null"/> for 100 milliseconds.</param>
    /// <param name="cancellationToken">The cancellation token.</param>
    /// <returns>The last value read, which the test then asserts, so a failure shows what was there instead.</returns>
    public static async Task<T> ReadAsync<T>(Func<Task<T>> read, Func<T, bool> isExpected, TimeSpan? timeout = null, TimeSpan? interval = null, CancellationToken cancellationToken = default)
    {
        ArgumentNullException.ThrowIfNull(read);
        ArgumentNullException.ThrowIfNull(isExpected);

        var until = TimeProvider.System.GetUtcNow() + (timeout ?? TimeSpan.FromSeconds(30));
        using var timer = new PeriodicTimer(interval ?? TimeSpan.FromMilliseconds(100));

        while (true)
        {
            var value = await read();

            if (isExpected(value) || TimeProvider.System.GetUtcNow() >= until)
            {
                return value;
            }

            await timer.WaitForNextTickAsync(cancellationToken);
        }
    }
}
