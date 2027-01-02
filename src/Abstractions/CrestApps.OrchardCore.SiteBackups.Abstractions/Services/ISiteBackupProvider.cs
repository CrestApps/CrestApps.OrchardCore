using CrestApps.OrchardCore.SiteBackups.Models;

namespace CrestApps.OrchardCore.SiteBackups.Services;

/// <summary>
/// Copies one kind of database and brings a copy back.
/// </summary>
public interface ISiteBackupProvider
{
    /// <summary>
    /// Gets the kind of database, by the name Orchard Core gives its provider.
    /// </summary>
    string DatabaseProvider { get; }

    /// <summary>
    /// Copies a database as it is at one moment, while the site goes on working.
    /// </summary>
    /// <param name="database">The database.</param>
    /// <param name="folder">An empty folder for the copy.</param>
    /// <param name="cancellationToken">The token to monitor for cancellation requests.</param>
    /// <returns>The copy.</returns>
    /// <exception cref="SiteBackupException">It can't be copied.</exception>
    Task<SiteDatabaseCopy> CopyAsync(SiteDatabase database, string folder, CancellationToken cancellationToken = default);

    /// <summary>
    /// Writes a copy into an empty database of the same kind.
    /// </summary>
    /// <param name="copy">What the backup says about the copy.</param>
    /// <param name="filePath">The copy, decrypted and not compressed by the store.</param>
    /// <param name="target">The empty database.</param>
    /// <param name="cancellationToken">The token to monitor for cancellation requests.</param>
    /// <returns>A task that ends when the database is complete.</returns>
    /// <exception cref="SiteBackupException">It can't be restored.</exception>
    Task RestoreAsync(SiteBackupDatabase copy, string filePath, SiteDatabase target, CancellationToken cancellationToken = default);

    /// <summary>
    /// Counts the rows of each table of a site.
    /// </summary>
    /// <param name="database">The database.</param>
    /// <param name="cancellationToken">The token to monitor for cancellation requests.</param>
    /// <returns>The rows by table.</returns>
    Task<Dictionary<string, long>> CountRowsAsync(SiteDatabase database, CancellationToken cancellationToken = default);
}
