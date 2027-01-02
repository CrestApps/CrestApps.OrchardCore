using CrestApps.OrchardCore.Integrations.Rmm.Models;

namespace CrestApps.OrchardCore.Integrations.Rmm.Services;

/// <summary>
/// Hears about RMM alerts and syncs, for workflows and notifications.
/// </summary>
public interface IRmmObserver
{
    /// <summary>An alert opened a ticket.</summary>
    /// <param name="alert">The alert.</param>
    /// <param name="cancellationToken">A token to cancel the work.</param>
    /// <returns>A task.</returns>
    Task AlertRaisedAsync(RmmAlert alert, CancellationToken cancellationToken = default)
        => Task.CompletedTask;

    /// <summary>An alert cleared.</summary>
    /// <param name="alert">The alert.</param>
    /// <param name="cancellationToken">A token to cancel the work.</param>
    /// <returns>A task.</returns>
    Task AlertClearedAsync(RmmAlert alert, CancellationToken cancellationToken = default)
        => Task.CompletedTask;

    /// <summary>A connection's devices were synced.</summary>
    /// <param name="connection">The connection.</param>
    /// <param name="result">The result.</param>
    /// <param name="cancellationToken">A token to cancel the work.</param>
    /// <returns>A task.</returns>
    Task DevicesSyncedAsync(RmmConnection connection, RmmSyncResult result, CancellationToken cancellationToken = default)
        => Task.CompletedTask;
}
