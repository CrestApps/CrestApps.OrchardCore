using CrestApps.OrchardCore.SiteBackups.Models;

namespace CrestApps.OrchardCore.SiteBackups.Services;

/// <summary>
/// Names the sites that can be backed up here.
/// </summary>
public interface ISiteBackupSubjects
{
    /// <summary>
    /// Lists the sites.
    /// </summary>
    /// <param name="cancellationToken">The token to monitor for cancellation requests.</param>
    /// <returns>The sites that are set up.</returns>
    Task<IReadOnlyList<SiteBackupSubject>> ListAsync(CancellationToken cancellationToken = default);

    /// <summary>
    /// Finds a site.
    /// </summary>
    /// <param name="siteId">The identifier of the site.</param>
    /// <param name="cancellationToken">The token to monitor for cancellation requests.</param>
    /// <returns>The site, or <see langword="null"/>.</returns>
    Task<SiteBackupSubject> FindAsync(string siteId, CancellationToken cancellationToken = default);

    /// <summary>
    /// Gets what has to be known to copy a site.
    /// </summary>
    /// <param name="siteId">The identifier of the site.</param>
    /// <param name="cancellationToken">The token to monitor for cancellation requests.</param>
    /// <returns>The site, or <see langword="null"/> when it is gone.</returns>
    Task<SiteBackupSource> GetSourceAsync(string siteId, CancellationToken cancellationToken = default);
}
