using CrestApps.OrchardCore.Integrations.Rmm.Core.Indexes;
using CrestApps.OrchardCore.Integrations.Rmm.Models;
using CrestApps.OrchardCore.YesSql.Core.Services;
using YesSql;

namespace CrestApps.OrchardCore.Integrations.Rmm.Core.Services;

/// <summary>
/// Keeps RMM devices.
/// </summary>
public sealed class RmmDeviceStore : DocumentCatalog<RmmDevice, RmmDeviceIndex>
{
    /// <summary>Initializes a new instance of the <see cref="RmmDeviceStore"/> class.</summary>
    public RmmDeviceStore(ISession session)
        : base(session)
    {
        CollectionName = RmmConstants.CollectionName;
    }

    /// <summary>
    /// Lists a connection's devices.
    /// </summary>
    /// <param name="connectionId">The connection.</param>
    /// <param name="cancellationToken">A token to cancel the work.</param>
    /// <returns>The devices.</returns>
    public async Task<IReadOnlyList<RmmDevice>> ListByConnectionAsync(string connectionId, CancellationToken cancellationToken = default)
        => await LoadedAsync(await Session.Query<RmmDevice, RmmDeviceIndex>(index => index.ConnectionId == connectionId, collection: CollectionName)
            .ListAsync(cancellationToken));

    /// <summary>
    /// Finds a device by its id in the tool.
    /// </summary>
    /// <param name="connectionId">The connection.</param>
    /// <param name="externalId">The device's id in the tool.</param>
    /// <param name="cancellationToken">A token to cancel the work.</param>
    /// <returns>The device, or <see langword="null"/>.</returns>
    public async Task<RmmDevice> FindAsync(string connectionId, string externalId, CancellationToken cancellationToken = default)
    {
        if (string.IsNullOrEmpty(connectionId) || string.IsNullOrEmpty(externalId))
        {
            return null;
        }

        var key = RmmIndexing.Cut(externalId, RmmIndexing.ExternalIdLength);
        var device = await Session.Query<RmmDevice, RmmDeviceIndex>(index => index.ConnectionId == connectionId && index.ExternalId == key, collection: CollectionName)
            .FirstOrDefaultAsync(cancellationToken);

        return device is null ? null : await LoadedAsync(device);
    }

    /// <summary>
    /// Counts an account's devices the tools still list.
    /// </summary>
    /// <param name="accountId">The account.</param>
    /// <param name="cancellationToken">A token to cancel the work.</param>
    /// <returns>The count.</returns>
    public Task<int> CountActiveAsync(string accountId, CancellationToken cancellationToken = default)
        => Session.QueryIndex<RmmDeviceIndex>(index => index.AccountId == accountId && index.Active, collection: CollectionName).CountAsync(cancellationToken);
}
