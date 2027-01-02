using CrestApps.OrchardCore.Integrations.Rmm.Core.Indexes;
using CrestApps.OrchardCore.Integrations.Rmm.Models;
using CrestApps.OrchardCore.YesSql.Core.Services;
using YesSql;

namespace CrestApps.OrchardCore.Integrations.Rmm.Core.Services;

/// <summary>
/// Keeps account mappings.
/// </summary>
public sealed class RmmAccountMappingStore : DocumentCatalog<RmmAccountMapping, RmmAccountMappingIndex>
{
    /// <summary>Initializes a new instance of the <see cref="RmmAccountMappingStore"/> class.</summary>
    public RmmAccountMappingStore(ISession session)
        : base(session)
    {
        CollectionName = RmmConstants.CollectionName;
    }

    /// <summary>
    /// Finds the mapping of an organization.
    /// </summary>
    /// <param name="connectionId">The connection.</param>
    /// <param name="externalOrganizationId">The organization's id in the tool.</param>
    /// <param name="cancellationToken">A token to cancel the work.</param>
    /// <returns>The mapping, or <see langword="null"/>.</returns>
    public async Task<RmmAccountMapping> FindAsync(string connectionId, string externalOrganizationId, CancellationToken cancellationToken = default)
    {
        if (string.IsNullOrEmpty(connectionId) || string.IsNullOrEmpty(externalOrganizationId))
        {
            return null;
        }

        var key = RmmIndexing.Cut(externalOrganizationId, RmmIndexing.ExternalIdLength);
        var mapping = await Session.Query<RmmAccountMapping, RmmAccountMappingIndex>(index => index.ConnectionId == connectionId && index.ExternalOrganizationId == key, collection: CollectionName)
            .FirstOrDefaultAsync(cancellationToken);

        return mapping is null ? null : await LoadedAsync(mapping);
    }

    /// <summary>
    /// Lists a connection's mappings.
    /// </summary>
    /// <param name="connectionId">The connection.</param>
    /// <param name="cancellationToken">A token to cancel the work.</param>
    /// <returns>The mappings.</returns>
    public async Task<IReadOnlyList<RmmAccountMapping>> ListByConnectionAsync(string connectionId, CancellationToken cancellationToken = default)
        => await LoadedAsync(await Session.Query<RmmAccountMapping, RmmAccountMappingIndex>(index => index.ConnectionId == connectionId, collection: CollectionName)
            .ListAsync(cancellationToken));
}
