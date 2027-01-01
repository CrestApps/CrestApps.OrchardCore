using CrestApps.OrchardCore.WorkQueues;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.Logging;
using OrchardCore.Modules;
using YesSql;

namespace CrestApps.OrchardCore.Learning.Moodle.Core.Moves;

/// <summary>
/// Keeps a run with the server that works on it while a batch takes long, such as a course with large files, so no other
/// server begins the same batch. It ends before the batch writes how far the run is.
/// </summary>
internal sealed class MoodleRunLease : IAsyncDisposable
{
    private readonly IServiceScopeFactory _scopes;
    private readonly IClock _clock;
    private readonly ILogger _logger;
    private readonly MoodleRun _work;
    private readonly TimeSpan _lease;
    private readonly CancellationTokenSource _ended = new();
    private readonly Task _renewing;

    /// <summary>
    /// Initializes a new instance of the <see cref="MoodleRunLease"/> class.
    /// </summary>
    /// <param name="scopes">Makes the scopes it saves in.</param>
    /// <param name="clock">The clock.</param>
    /// <param name="logger">The logger.</param>
    /// <param name="work">The run, as this server claimed it.</param>
    /// <param name="lease">How long a lease lasts.</param>
    public MoodleRunLease(IServiceScopeFactory scopes, IClock clock, ILogger logger, MoodleRun work, TimeSpan lease)
    {
        _scopes = scopes;
        _clock = clock;
        _logger = logger;
        _work = work;
        _lease = lease;
        _renewing = Task.Run(RenewAsync);
    }

    /// <inheritdoc />
    public async ValueTask DisposeAsync()
    {
        await _ended.CancelAsync();
        await _renewing;
        _ended.Dispose();
    }

    private async Task RenewAsync()
    {
        using var timer = new PeriodicTimer(_lease / 3);

        try
        {
            while (await timer.WaitForNextTickAsync(_ended.Token))
            {
                await TryRenewAsync();
            }
        }
        catch (OperationCanceledException)
        {
            // The batch is done.
        }
    }

    private async Task TryRenewAsync()
    {
        try
        {
            await using var scope = _scopes.CreateAsyncScope();
            var store = scope.ServiceProvider.GetRequiredService<IMoodleRunStore>();

            if (await store.FindAsync(_work.ItemId, CancellationToken.None) is not { Status: LeasedWorkItemStatus.Claimed } stored ||
                stored.OwnerToken != _work.OwnerToken ||
                stored.FenceToken != _work.FenceToken)
            {
                return;
            }

            stored.NextAttemptUtc = _clock.UtcNow + _lease;
            await store.SaveAsync(stored, CancellationToken.None);
            await scope.ServiceProvider.GetRequiredService<ISession>().SaveChangesAsync(CancellationToken.None);
        }
        catch (Exception exception)
        {
            // The next turn tries again, and a lease that did run out is found when the batch saves.
            _logger.LogWarning(exception, "The lease of the move '{RunId}' could not be renewed.", _work.ItemId);
        }
    }
}
