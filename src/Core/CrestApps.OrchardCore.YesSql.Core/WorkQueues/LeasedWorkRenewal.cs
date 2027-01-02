using CrestApps.Core.Models;
using CrestApps.OrchardCore.WorkQueues;
using Microsoft.Extensions.Logging;
using OrchardCore.Modules;

namespace CrestApps.OrchardCore.YesSql.Core.WorkQueues;

/// <summary>
/// Keeps an item with the worker that has it while one step takes long, such as a large file, so no other server begins
/// the same work. Dispose it before the worker writes the outcome.
/// </summary>
/// <typeparam name="T">The work item type.</typeparam>
public sealed class LeasedWorkRenewal<T> : IAsyncDisposable
    where T : CatalogItem, ILeasedWorkItem
{
    private readonly ILeasedWorkQueue<T> _queue;
    private readonly IClock _clock;
    private readonly ILogger _logger;
    private readonly T _work;
    private readonly TimeSpan _lease;
    private readonly CancellationTokenSource _ended = new();
    private readonly CancellationTokenSource _lost = new();
    private readonly Task _renewing;

    /// <summary>
    /// Initializes a new instance of the <see cref="LeasedWorkRenewal{T}"/> class.
    /// </summary>
    /// <param name="queue">The queue. It commits each renewal at once, outside the session of the work.</param>
    /// <param name="clock">The clock.</param>
    /// <param name="logger">The logger.</param>
    /// <param name="work">The item, as this worker claimed it.</param>
    /// <param name="lease">How long a lease lasts.</param>
    public LeasedWorkRenewal(ILeasedWorkQueue<T> queue, IClock clock, ILogger logger, T work, TimeSpan lease)
    {
        ArgumentNullException.ThrowIfNull(queue);
        ArgumentNullException.ThrowIfNull(clock);
        ArgumentNullException.ThrowIfNull(logger);
        ArgumentNullException.ThrowIfNull(work);
        ArgumentOutOfRangeException.ThrowIfLessThanOrEqual(lease, TimeSpan.Zero);

        _queue = queue;
        _clock = clock;
        _logger = logger;
        _work = work;
        _lease = lease;
        Lost = _lost.Token;
        _renewing = Task.Run(RenewAsync);
    }

    /// <summary>
    /// Gets a token that is canceled once another worker has the item, so this one stops.
    /// </summary>
    public CancellationToken Lost { get; }

    /// <summary>
    /// Gets whether a stored item is still the claim of a worker.
    /// </summary>
    /// <param name="stored">The item as it is stored.</param>
    /// <param name="claimed">The item as the worker claimed it.</param>
    /// <returns><see langword="true"/> when nobody took the item over.</returns>
    public static bool IsHeld(T stored, T claimed)
        => stored is { Status: LeasedWorkItemStatus.Claimed } &&
            stored.OwnerToken == claimed.OwnerToken &&
            stored.FenceToken == claimed.FenceToken;

    /// <inheritdoc />
    public async ValueTask DisposeAsync()
    {
        await _ended.CancelAsync();
        await _renewing;
        _ended.Dispose();
        _lost.Dispose();
    }

    private async Task RenewAsync()
    {
        using var timer = new PeriodicTimer(_lease / 3);

        try
        {
            while (await timer.WaitForNextTickAsync(_ended.Token))
            {
                if (!await TryRenewAsync())
                {
                    await _lost.CancelAsync();

                    return;
                }
            }
        }
        catch (OperationCanceledException)
        {
            // The step is done.
        }
    }

    private async Task<bool> TryRenewAsync()
    {
        try
        {
            var isHeld = true;

            await _queue.UpdateAsync(_work.ItemId, stored =>
            {
                isHeld = IsHeld(stored, _work);

                if (isHeld)
                {
                    stored.NextAttemptUtc = _clock.UtcNow + _lease;
                }

                return isHeld;
            }, CancellationToken.None);

            return isHeld;
        }
        catch (Exception exception)
        {
            // The next turn tries again, and a lease that did run out is found when the worker saves.
            _logger.LogWarning(exception, "The lease of the {WorkType} '{WorkId}' could not be renewed.", typeof(T).Name, _work.ItemId);

            return true;
        }
    }
}
