using CrestApps.OrchardCore.SiteBackups.Models;

namespace CrestApps.OrchardCore.SiteBackups.Services;

/// <summary>
/// Asks for restores of sites and says how they stand.
/// </summary>
public interface ISiteRestoreService
{
    /// <summary>
    /// Asks for a restore. It is done beside everything else, and the site answers until the restored copy is complete.
    /// </summary>
    /// <param name="request">What to restore.</param>
    /// <param name="cancellationToken">The token to monitor for cancellation requests.</param>
    /// <returns>The restore, or <see langword="null"/> when the site is gone or another restore of it isn't done yet.</returns>
    Task<SiteRestore> RequestAsync(SiteRestoreRequest request, CancellationToken cancellationToken = default);

    /// <summary>
    /// Asks for the weekly trial of a random site when it is due.
    /// </summary>
    /// <param name="cancellationToken">The token to monitor for cancellation requests.</param>
    /// <returns>The trial, or <see langword="null"/>.</returns>
    Task<SiteRestore> RequestDueDrillAsync(CancellationToken cancellationToken = default);

    /// <summary>
    /// Gets the moments a site can be restored to between its backups.
    /// </summary>
    /// <param name="siteId">The site.</param>
    /// <param name="cancellationToken">The token to monitor for cancellation requests.</param>
    /// <returns>The moments, or <see langword="null"/> when only its backups can be restored.</returns>
    Task<SiteMomentRange> GetMomentsAsync(string siteId, CancellationToken cancellationToken = default);

    /// <summary>
    /// Gets how the restores of a site stand.
    /// </summary>
    /// <param name="siteId">The site.</param>
    /// <param name="cancellationToken">The token to monitor for cancellation requests.</param>
    /// <returns>The state.</returns>
    Task<SiteRestoreState> GetStateAsync(string siteId, CancellationToken cancellationToken = default);

    /// <summary>
    /// Finds the newest trial that ended.
    /// </summary>
    /// <param name="cancellationToken">The token to monitor for cancellation requests.</param>
    /// <returns>The trial, or <see langword="null"/>.</returns>
    Task<SiteRestore> FindNewestDrillAsync(CancellationToken cancellationToken = default);
}
