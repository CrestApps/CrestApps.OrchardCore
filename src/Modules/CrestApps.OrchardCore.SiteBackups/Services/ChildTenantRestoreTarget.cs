using CrestApps.OrchardCore.SiteBackups.Models;
using CrestApps.OrchardCore.TenantHierarchy;
using CrestApps.OrchardCore.TenantHierarchy.Models;
using CrestApps.OrchardCore.TenantHierarchy.Services;

namespace CrestApps.OrchardCore.SiteBackups.Services;

/// <summary>
/// Restores child tenants of this parent tenant. The broker makes the databases and folders and moves the child tenants.
/// </summary>
internal sealed class ChildTenantRestoreTarget : ISiteRestoreTarget
{
    private readonly ITenantHierarchyBroker _broker;

    /// <summary>
    /// Initializes a new instance of the <see cref="ChildTenantRestoreTarget"/> class.
    /// </summary>
    /// <param name="broker">Reaches the child tenants.</param>
    public ChildTenantRestoreTarget(ITenantHierarchyBroker broker)
    {
        _broker = broker;
    }

    /// <inheritdoc/>
    public async Task<SiteRestorePlace> CreatePlaceAsync(string siteId, CancellationToken cancellationToken = default)
    {
        var (result, place) = await _broker.CreateChildPlaceAsync(siteId, cancellationToken);

        return result.Succeeded
            ? new SiteRestorePlace(place.Id, place.Folder, new SiteDatabase
            {
                Provider = place.DatabaseProvider,
                ConnectionString = place.ConnectionString,
                Schema = place.Schema,
            })
            : throw new SiteBackupException(SiteBackupErrors.NoPlace);
    }

    /// <inheritdoc/>
    public async Task RemoveUnusedPlacesAsync(string siteId, CancellationToken cancellationToken = default)
    {
        if (await _broker.GetChildAsync(siteId) is not { } child)
        {
            return;
        }

        foreach (var place in child.Entry.Replacements.Where(place => place.State == ChildTenantReplacementState.Prepared).ToList())
        {
            await _broker.RemoveChildPlaceAsync(siteId, place.Id, cancellationToken);
        }
    }

    /// <inheritdoc/>
    public async Task<string> SwitchAsync(string siteId, string placeId, DateTime? restorePointUtc, CancellationToken cancellationToken = default)
    {
        var (result, keptId) = await _broker.SwitchChildAsync(siteId, placeId, restorePointUtc, cancellationToken);

        if (keptId is not null)
        {
            return result.Succeeded ? null : SiteBackupErrors.ResumeFailed;
        }

        throw new SiteBackupException(result.IsBusy ? SiteBackupErrors.SiteBusy : SiteBackupErrors.SwitchFailed);
    }

    /// <inheritdoc/>
    public async Task<string> ReleaseAsync(string siteId, bool skipCatchUp = false, CancellationToken cancellationToken = default)
        => (await _broker.ReleaseChildWorkAsync(siteId, skipCatchUp, cancellationToken)).Error;

    /// <inheritdoc/>
    public async Task<string> RemoveKeptAsync(string siteId, string placeId, CancellationToken cancellationToken = default)
        => (await _broker.RemoveChildPlaceAsync(siteId, placeId, cancellationToken)).Error;

    /// <inheritdoc/>
    public async Task<SiteRestoreTargetState> GetStateAsync(string siteId, CancellationToken cancellationToken = default)
        => await _broker.GetChildAsync(siteId) is { } child
            ? new SiteRestoreTargetState
            {
                HeldSinceUtc = child.RestorePointUtc,
                IsRunning = child.State == ChildTenantRuntimeState.Running,
                Address = child.Address,
                Kept =
                [
                    .. child.Entry.Replacements
                        .Where(place => place.State == ChildTenantReplacementState.Kept)
                        .OrderByDescending(place => place.CreatedUtc)
                        .Select(place => new SiteKeptCopy(place.Id, place.CreatedUtc)),
                ],
            }
            : null;
}
