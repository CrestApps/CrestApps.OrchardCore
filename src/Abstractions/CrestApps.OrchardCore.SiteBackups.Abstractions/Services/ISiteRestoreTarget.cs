using CrestApps.OrchardCore.SiteBackups.Models;

namespace CrestApps.OrchardCore.SiteBackups.Services;

/// <summary>
/// Makes room for restored copies of sites and moves the sites to them.
/// </summary>
public interface ISiteRestoreTarget
{
    /// <summary>
    /// Makes an empty database and folder beside a site.
    /// </summary>
    /// <param name="siteId">The site.</param>
    /// <param name="cancellationToken">The token to monitor for cancellation requests.</param>
    /// <returns>The place.</returns>
    /// <exception cref="SiteBackupException">None could be made.</exception>
    Task<SiteRestorePlace> CreatePlaceAsync(string siteId, CancellationToken cancellationToken = default);

    /// <summary>
    /// Removes every place of a site that was made for a restore and isn't in use.
    /// </summary>
    /// <param name="siteId">The site.</param>
    /// <param name="cancellationToken">The token to monitor for cancellation requests.</param>
    /// <returns>A task that ends when they are gone.</returns>
    Task RemoveUnusedPlacesAsync(string siteId, CancellationToken cancellationToken = default);

    /// <summary>
    /// Moves a site to a place. What it was before is kept, and it does nothing by itself until <see cref="ReleaseAsync"/>.
    /// Call it again after the application stopped in between.
    /// </summary>
    /// <param name="siteId">The site.</param>
    /// <param name="placeId">The place, or a copy that was kept.</param>
    /// <param name="restorePointUtc">The UTC moment it shows, or <see langword="null"/> for a copy that was kept.</param>
    /// <param name="cancellationToken">The token to monitor for cancellation requests.</param>
    /// <returns><see langword="null"/>, or <see cref="SiteBackupErrors.ResumeFailed"/> when the site was moved and doesn't answer.</returns>
    /// <exception cref="SiteBackupException">It wasn't moved and goes on as before.</exception>
    Task<string> SwitchAsync(string siteId, string placeId, DateTime? restorePointUtc, CancellationToken cancellationToken = default);

    /// <summary>
    /// Lets a restored site work by itself again, after it caught up with what happened outside it.
    /// </summary>
    /// <param name="siteId">The site.</param>
    /// <param name="skipCatchUp">Whether it starts although it may not know what happened.</param>
    /// <param name="cancellationToken">The token to monitor for cancellation requests.</param>
    /// <returns>What stopped it, as a text for people, or <see langword="null"/>.</returns>
    Task<string> ReleaseAsync(string siteId, bool skipCatchUp = false, CancellationToken cancellationToken = default);

    /// <summary>
    /// Removes a copy that was kept.
    /// </summary>
    /// <param name="siteId">The site.</param>
    /// <param name="placeId">The copy.</param>
    /// <param name="cancellationToken">The token to monitor for cancellation requests.</param>
    /// <returns>What stopped it, as a text for people, or <see langword="null"/>.</returns>
    Task<string> RemoveKeptAsync(string siteId, string placeId, CancellationToken cancellationToken = default);

    /// <summary>
    /// Gets what is left to do for a site.
    /// </summary>
    /// <param name="siteId">The site.</param>
    /// <param name="cancellationToken">The token to monitor for cancellation requests.</param>
    /// <returns>The state, or <see langword="null"/> when there is no such site.</returns>
    Task<SiteRestoreTargetState> GetStateAsync(string siteId, CancellationToken cancellationToken = default);
}
