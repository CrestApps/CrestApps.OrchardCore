using CrestApps.OrchardCore.Integrations.Rmm.Models;

namespace CrestApps.OrchardCore.Integrations.Rmm.Services;

/// <summary>
/// Syncs a connection's devices: lists them through the provider, keeps a device record each, maps them to accounts.
/// </summary>
public interface IRmmSyncService
{
    /// <summary>
    /// Syncs a connection's devices.
    /// </summary>
    /// <param name="connection">The connection.</param>
    /// <param name="cancellationToken">A token to cancel the work.</param>
    /// <returns>The devices.</returns>
    Task<RmmSyncResult> SyncAsync(RmmConnection connection, CancellationToken cancellationToken = default);

    /// <summary>
    /// Lists the organizations of a connection's tool.
    /// </summary>
    /// <param name="connection">The connection.</param>
    /// <param name="cancellationToken">A token to cancel the work.</param>
    /// <returns>The organizations, or an empty list when the tool can't be reached.</returns>
    Task<IReadOnlyList<RmmOrganizationInfo>> ListOrganizationsAsync(RmmConnection connection, CancellationToken cancellationToken = default);
}
