using CrestApps.OrchardCore.SiteBackups.Models;

namespace CrestApps.OrchardCore.SiteBackups.Services;

/// <summary>
/// Copies the database of a site as it was at any moment, from the log its database server keeps.
/// </summary>
public interface ISiteMomentProvider
{
    /// <summary>
    /// Gets the kind of database, as Orchard Core names it.
    /// </summary>
    string DatabaseProvider { get; }

    /// <summary>
    /// Gets the moments a database can be copied at.
    /// </summary>
    /// <param name="database">The database.</param>
    /// <returns>The moments, or <see langword="null"/> when the host keeps no log of its server.</returns>
    SiteMomentRange GetRange(SiteDatabase database);

    /// <summary>
    /// Copies the database as it was. The live database isn't read.
    /// </summary>
    /// <param name="database">The database.</param>
    /// <param name="momentUtc">The UTC moment.</param>
    /// <param name="folder">The folder to work in, which is large enough for the whole database server.</param>
    /// <param name="cancellationToken">The token to monitor for cancellation requests.</param>
    /// <returns>The copy.</returns>
    /// <exception cref="SiteBackupException">It couldn't be copied.</exception>
    Task<SiteDatabaseCopy> CopyAsync(SiteDatabase database, DateTime momentUtc, string folder, CancellationToken cancellationToken = default);
}
