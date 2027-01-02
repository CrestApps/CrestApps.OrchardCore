using CrestApps.OrchardCore.Integrations.Rmm.Core.Indexes;
using CrestApps.OrchardCore.Integrations.Rmm.Models;
using CrestApps.OrchardCore.YesSql.Core.Services;
using YesSql;

namespace CrestApps.OrchardCore.Integrations.Rmm.Core.Services;

/// <summary>
/// Keeps RMM connections.
/// </summary>
public sealed class RmmConnectionStore : DocumentCatalog<RmmConnection, RmmConnectionIndex>
{
    /// <summary>Initializes a new instance of the <see cref="RmmConnectionStore"/> class.</summary>
    public RmmConnectionStore(ISession session)
        : base(session)
    {
        CollectionName = RmmConstants.CollectionName;
    }

    /// <summary>
    /// Lists the connections that are on.
    /// </summary>
    /// <param name="cancellationToken">A token to cancel the work.</param>
    /// <returns>The connections.</returns>
    public async Task<IReadOnlyList<RmmConnection>> ListEnabledAsync(CancellationToken cancellationToken = default)
        => await LoadedAsync(await Session.Query<RmmConnection, RmmConnectionIndex>(index => index.Enabled, collection: CollectionName)
            .OrderBy(index => index.Name)
            .ListAsync(cancellationToken));
}
