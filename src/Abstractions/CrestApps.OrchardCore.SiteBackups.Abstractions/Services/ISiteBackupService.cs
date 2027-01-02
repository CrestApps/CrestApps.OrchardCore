using CrestApps.OrchardCore.SiteBackups.Models;

namespace CrestApps.OrchardCore.SiteBackups.Services;

/// <summary>
/// Takes, lists and removes the backups of sites. Callers check <see cref="SiteBackupsPermissions.ManageSiteBackups"/>.
/// </summary>
public interface ISiteBackupService
{
    /// <summary>
    /// Looks whether backups can be taken here.
    /// </summary>
    /// <param name="cancellationToken">The token to monitor for cancellation requests.</param>
    /// <returns>Why not, as one of <see cref="SiteBackupErrors"/>, or <see langword="null"/>.</returns>
    Task<string> CheckAsync(CancellationToken cancellationToken = default);

    /// <summary>
    /// Asks for a backup of a site, which is taken in the background.
    /// </summary>
    /// <param name="siteId">The identifier of the site.</param>
    /// <param name="reason">Why.</param>
    /// <param name="requestedBy">Who asks for it, or <see langword="null"/>.</param>
    /// <param name="cancellationToken">The token to monitor for cancellation requests.</param>
    /// <returns>The backup, the one that is open already, or <see langword="null"/> when the site is gone or its backups are being removed.</returns>
    Task<SiteBackup> RequestAsync(string siteId, SiteBackupReason reason, string requestedBy = null, CancellationToken cancellationToken = default);

    /// <summary>
    /// Asks for a backup of every site that is due.
    /// </summary>
    /// <param name="cancellationToken">The token to monitor for cancellation requests.</param>
    /// <returns>How many were asked for.</returns>
    Task<int> RequestDueAsync(CancellationToken cancellationToken = default);

    /// <summary>
    /// Finds a backup.
    /// </summary>
    /// <param name="backupId">The identifier of the backup.</param>
    /// <param name="cancellationToken">The token to monitor for cancellation requests.</param>
    /// <returns>The backup, or <see langword="null"/>.</returns>
    Task<SiteBackup> FindAsync(string backupId, CancellationToken cancellationToken = default);

    /// <summary>
    /// Lists the backups of a site, newest first.
    /// </summary>
    /// <param name="siteId">The identifier of the site.</param>
    /// <param name="page">The page, from 1.</param>
    /// <param name="pageSize">How many a page has.</param>
    /// <param name="cancellationToken">The token to monitor for cancellation requests.</param>
    /// <returns>The page and how many there are in all.</returns>
    Task<(IReadOnlyList<SiteBackup> Backups, int TotalCount)> PageAsync(string siteId, int page, int pageSize, CancellationToken cancellationToken = default);

    /// <summary>
    /// Gets how the backups of some sites stand.
    /// </summary>
    /// <param name="siteIds">The identifiers of the sites.</param>
    /// <param name="cancellationToken">The token to monitor for cancellation requests.</param>
    /// <returns>A state for each site that has or had a backup.</returns>
    Task<IReadOnlyDictionary<string, SiteBackupState>> GetStatesAsync(IReadOnlyCollection<string> siteIds, CancellationToken cancellationToken = default);

    /// <summary>
    /// Removes a backup that is not being taken. Content that other backups share stays.
    /// </summary>
    /// <param name="backupId">The identifier of the backup.</param>
    /// <param name="cancellationToken">The token to monitor for cancellation requests.</param>
    /// <returns><see langword="true"/> when it is gone.</returns>
    Task<bool> RemoveAsync(string backupId, CancellationToken cancellationToken = default);
}
