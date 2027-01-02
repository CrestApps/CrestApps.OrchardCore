using CrestApps.OrchardCore.SiteBackups.Models;
using CrestApps.OrchardCore.SiteBackups.Services;

namespace CrestApps.OrchardCore.SiteBackups.Core.Services;

/// <summary>
/// Brings a copy of a site back beside it, and compares it with what the backup says.
/// </summary>
public sealed class SiteRestorer
{
    private const string DatabaseFileName = "database";

    private readonly SiteBackupReader _reader;
    private readonly IEnumerable<ISiteBackupProvider> _providers;

    /// <summary>
    /// Initializes a new instance of the <see cref="SiteRestorer"/> class.
    /// </summary>
    /// <param name="reader">Reads the backup.</param>
    /// <param name="providers">What brings each kind of database back.</param>
    public SiteRestorer(SiteBackupReader reader, IEnumerable<ISiteBackupProvider> providers)
    {
        _reader = reader;
        _providers = providers;
    }

    /// <summary>
    /// Gets what a backup holds.
    /// </summary>
    /// <param name="siteId">The site.</param>
    /// <param name="backupId">The backup.</param>
    /// <param name="workFolder">The folder the copy of the database is decrypted in.</param>
    /// <param name="cancellationToken">The token to monitor for cancellation requests.</param>
    /// <returns>The content.</returns>
    /// <exception cref="SiteBackupException">The backup isn't there, was changed or was cut off.</exception>
    public async Task<SiteRestoreContent> OpenBackupAsync(string siteId, string backupId, string workFolder, CancellationToken cancellationToken = default)
    {
        var manifest = await _reader.ReadManifestAsync(siteId, backupId, cancellationToken);
        var file = Path.Combine(workFolder, DatabaseFileName);
        await _reader.ExtractDatabaseAsync(manifest, file, cancellationToken);

        return new SiteRestoreContent(
            manifest.Database,
            file,
            manifest.TakenUtc,
            (folder, token) => _reader.ExtractFilesAsync(manifest, folder, token));
    }

    /// <summary>
    /// Fills an empty place.
    /// </summary>
    /// <param name="content">What to bring back.</param>
    /// <param name="place">The place.</param>
    /// <param name="onStage">Hears how far it is.</param>
    /// <param name="cancellationToken">The token to monitor for cancellation requests.</param>
    /// <returns>A task that ends when the copy is complete and was compared.</returns>
    /// <exception cref="SiteBackupException">The copy isn't what it should be.</exception>
    public async Task RestoreAsync(SiteRestoreContent content, SiteRestorePlace place, Func<SiteRestoreStage, Task> onStage, CancellationToken cancellationToken = default)
    {
        ArgumentNullException.ThrowIfNull(content);
        ArgumentNullException.ThrowIfNull(place);
        ArgumentNullException.ThrowIfNull(onStage);

        if (!string.Equals(content.Database.Provider, place.Database.Provider, StringComparison.OrdinalIgnoreCase) ||
            (content.Database.Schema ?? string.Empty) != (place.Database.Schema ?? string.Empty))
        {
            throw new SiteBackupException(SiteBackupErrors.DatabaseChanged, $"The backup is of '{content.Database.Provider}', and the site is on '{place.Database.Provider}'.");
        }

        var provider = _providers.LastOrDefault(provider => string.Equals(provider.DatabaseProvider, place.Database.Provider, StringComparison.OrdinalIgnoreCase))
            ?? throw new SiteBackupException(SiteBackupErrors.DatabaseNotSupported, $"Nothing here restores '{place.Database.Provider}'.");

        await provider.RestoreAsync(content.Database, content.DatabaseFile, place.Database, cancellationToken);
        Compare(content.Database.Rows, await provider.CountRowsAsync(place.Database, cancellationToken));

        // A site can be larger than the free space here.
        File.Delete(content.DatabaseFile);

        await onStage(SiteRestoreStage.Files);

        // Each file is compared with its hash while it is written.
        await content.WriteFilesAsync(place.Folder, cancellationToken);
    }

    private static void Compare(Dictionary<string, long> expected, Dictionary<string, long> actual)
    {
        foreach (var (table, rows) in expected)
        {
            if (!actual.TryGetValue(table, out var found) || found != rows)
            {
                throw new SiteBackupException(SiteBackupErrors.BackupDamaged, $"The table '{table}' has {found} rows, and the backup says {rows}.");
            }
        }

        if (actual.Count != expected.Count)
        {
            throw new SiteBackupException(SiteBackupErrors.BackupDamaged, "The restored database has tables the backup doesn't name.");
        }
    }
}
