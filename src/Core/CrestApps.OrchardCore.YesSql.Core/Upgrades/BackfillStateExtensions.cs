using CrestApps.OrchardCore.Locking;
using Microsoft.Extensions.DependencyInjection;
using OrchardCore.Data.Documents;
using OrchardCore.Documents;
using OrchardCore.Environment.Shell.Scope;
using OrchardCore.Locking.Distributed;

namespace CrestApps.OrchardCore.YesSql.Core.Upgrades;

/// <summary>
/// Saves how far the backfills that share a document got.
/// </summary>
public static class BackfillStateExtensions
{
    private static readonly TimeSpan _lockTimeout = TimeSpan.FromSeconds(30);
    private static readonly TimeSpan _lockExpiration = TimeSpan.FromMinutes(1);

    /// <summary>
    /// Changes a document that several backfills keep their progress in. They run at the same time, so the document is
    /// read again and saved in a scope of its own, one backfill after the other: none loses what another one saved.
    /// </summary>
    /// <typeparam name="TState">The type of the document.</typeparam>
    /// <param name="serviceProvider">The services of the backfill.</param>
    /// <param name="change">Changes the document. It should only touch what belongs to the backfill.</param>
    /// <returns>A task that completes when the document is saved.</returns>
    public static async Task UpdateBackfillStateAsync<TState>(this IServiceProvider serviceProvider, Action<TState> change)
        where TState : class, IDocument, new()
    {
        ArgumentNullException.ThrowIfNull(serviceProvider);
        ArgumentNullException.ThrowIfNull(change);

        var (locker, locked) = await serviceProvider.GetRequiredService<IDistributedLock>()
            .TryAcquireLockAsync($"BackfillState:{typeof(TState).FullName}", _lockTimeout, _lockExpiration);

        if (!locked)
        {
            throw new InvalidOperationException($"The progress in '{typeof(TState).Name}' is locked by another backfill. The next run does this batch again.");
        }

        await using var acquiredLock = locker;

        if (ShellScope.Current is null)
        {
            await SaveAsync(serviceProvider, change);
        }
        else
        {
            await ShellScope.UsingChildScopeAsync(scope => SaveAsync(scope.ServiceProvider, change));
        }
    }

    private static async Task SaveAsync<TState>(IServiceProvider serviceProvider, Action<TState> change)
        where TState : class, IDocument, new()
    {
        var manager = serviceProvider.GetRequiredService<IDocumentManager<TState>>();
        var state = await manager.GetOrCreateMutableAsync();

        change(state);

        await manager.UpdateAsync(state);
    }
}
