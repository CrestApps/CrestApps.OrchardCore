using CrestApps.OrchardCore.ContentTransfer;
using CrestApps.OrchardCore.ContentTransfer.Ledger;
using Microsoft.Extensions.Options;
using OrchardCore.Modules;

namespace CrestApps.OrchardCore.Learning.Moodle.Core.Moves;

/// <summary>
/// Deletes the uploaded backups and packages some time after the last run read them. They hold everything Moodle knows
/// about its people, and nobody needs them once the move is done. What was carried, the runs and the answers stay.
/// </summary>
public sealed class MoodleSourceCleaner
{
    private const int PageSize = 50;

    private readonly IMoodleSourceStore _sources;
    private readonly IImportRunStore _runs;
    private readonly MoodleSourceGuard _guard;
    private readonly MoodleSourceFiles _files;
    private readonly MoodleSourceWorkspaces _workspaces;
    private readonly IContentTransferFileStore _transferFiles;
    private readonly IClock _clock;
    private readonly MoodleMoveOptions _options;

    /// <summary>
    /// Initializes a new instance of the <see cref="MoodleSourceCleaner"/> class.
    /// </summary>
    /// <param name="sources">The moves.</param>
    /// <param name="runs">The runs of the import ledger.</param>
    /// <param name="guard">Lets one change at a time be made.</param>
    /// <param name="files">The stored backups and packages.</param>
    /// <param name="workspaces">The extracted ones.</param>
    /// <param name="transferFiles">The files the importer of courses reads.</param>
    /// <param name="clock">The clock.</param>
    /// <param name="options">The options of the move.</param>
    public MoodleSourceCleaner(
        IMoodleSourceStore sources,
        IImportRunStore runs,
        MoodleSourceGuard guard,
        MoodleSourceFiles files,
        MoodleSourceWorkspaces workspaces,
        IContentTransferFileStore transferFiles,
        IClock clock,
        IOptions<MoodleMoveOptions> options)
    {
        _sources = sources;
        _runs = runs;
        _guard = guard;
        _files = files;
        _workspaces = workspaces;
        _transferFiles = transferFiles;
        _clock = clock;
        _options = options.Value;
    }

    /// <summary>
    /// Gets when the backups and packages of a move are deleted, unless a run reads them before.
    /// </summary>
    /// <param name="source">The move.</param>
    /// <param name="cancellationToken">A token to cancel the work.</param>
    /// <returns>The time in UTC, or <see langword="null"/> when there is nothing to delete.</returns>
    public async Task<DateTime?> GetDeletionTimeAsync(MoodleSource source, CancellationToken cancellationToken = default)
    {
        ArgumentNullException.ThrowIfNull(source);

        if (source.Files.Count == 0 && source.Packages.Count == 0)
        {
            return null;
        }

        var used = source.ModifiedUtc;

        foreach (var importer in new[] { MoodleConstants.Importer, MoodleConstants.ComparisonImporter })
        {
            // The newest runs come first, and the last one of the site is what counts.
            if (source.SiteKey is not null && await FindLastRunAsync(importer, source.GetSourceSystem(), used, cancellationToken) is { } last)
            {
                used = last;
            }
        }

        return used + _options.FileLifetime;
    }

    /// <summary>
    /// Deletes the backups and packages whose day has come.
    /// </summary>
    /// <param name="cancellationToken">A token to cancel the work.</param>
    /// <returns>How many moves had theirs deleted.</returns>
    public async Task<int> DeleteDueAsync(CancellationToken cancellationToken = default)
    {
        var deleted = 0;
        var ids = new List<string>();

        for (var skip = 0; ; skip += PageSize)
        {
            var (_, sources) = await _sources.PageNewestAsync(skip, PageSize, cancellationToken);

            foreach (var source in sources)
            {
                if (await GetDeletionTimeAsync(source, cancellationToken) <= _clock.UtcNow)
                {
                    ids.Add(source.ItemId);
                }
            }

            if (sources.Count < PageSize)
            {
                break;
            }
        }

        foreach (var id in ids)
        {
            if ((await _guard.ChangeAsync(id, DeleteFilesAsync, cancellationToken)).Succeeded)
            {
                deleted++;
            }
        }

        if (await IsQuietAsync(cancellationToken))
        {
            // A course that was lent to the importer stays there only when the server stopped in the middle of it.
            await _transferFiles.TryDeleteDirectoryAsync(MoodleCourseBackups.FolderName);
        }

        return deleted;
    }

    private async Task<MoodleSourceResult> DeleteFilesAsync(MoodleSource source)
    {
        var packages = source.Packages.ToList();
        var files = source.Files.ToList();

        source.Packages.Clear();
        source.Files.Clear();
        source.ProtectedPeppers.Clear();
        source.FilesDeletedUtc = _clock.UtcNow;

        await _guard.SaveAsync(source, CancellationToken.None);
        await _files.DeleteAsync(new MoodleSource { Packages = packages, Files = files });
        _workspaces.Remove(source.ItemId);

        return new MoodleSourceResult { Source = source };
    }

    private async Task<DateTime?> FindLastRunAsync(string importer, string sourceSystem, DateTime since, CancellationToken cancellationToken)
    {
        for (var skip = 0; ; skip += PageSize)
        {
            var (_, runs) = await _runs.PageByImporterAsync(importer, skip, PageSize, cancellationToken);

            foreach (var run in runs)
            {
                var ended = run.EndedUtc ?? run.CreatedUtc;

                if (run.SourceSystem == sourceSystem && ended > since)
                {
                    return ended;
                }
            }

            // Runs are in the order they were started, so nothing later can follow.
            if (runs.Count < PageSize || runs[^1].CreatedUtc < since - _options.FileLifetime)
            {
                return null;
            }
        }
    }

    private async Task<bool> IsQuietAsync(CancellationToken cancellationToken)
        => (await _runs.GetOpenAsync(MoodleConstants.Importer, cancellationToken)).Count == 0;
}
