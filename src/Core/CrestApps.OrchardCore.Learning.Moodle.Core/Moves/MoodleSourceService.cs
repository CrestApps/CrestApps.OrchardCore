using System.Globalization;
using System.Security.Cryptography;
using CrestApps.Core;
using CrestApps.OrchardCore.ContentTransfer;
using CrestApps.OrchardCore.ContentTransfer.Ledger;
using CrestApps.OrchardCore.Learning.Moodle.Core.Records;
using Microsoft.Extensions.Options;
using OrchardCore.Locking.Distributed;
using OrchardCore.Modules;
using YesSql;

namespace CrestApps.OrchardCore.Learning.Moodle.Core.Moves;

/// <summary>
/// Makes and changes the sources of runs.
/// </summary>
public sealed class MoodleSourceService : IMoodleSourceService
{
    private static readonly TimeSpan _lockTimeout = TimeSpan.FromSeconds(30);
    private static readonly TimeSpan _lockExpiration = TimeSpan.FromMinutes(5);

    private readonly IMoodleSourceStore _sources;
    private readonly IImportRunStore _runs;
    private readonly IMoodleRunStore _work;
    private readonly MoodleSourceWorkspaces _workspaces;
    private readonly IContentTransferFileStore _files;
    private readonly IDistributedLock _locks;
    private readonly ISession _session;
    private readonly IClock _clock;
    private readonly MoodleMoveOptions _options;

    /// <summary>
    /// Initializes a new instance of the <see cref="MoodleSourceService"/> class.
    /// </summary>
    /// <param name="sources">The sources.</param>
    /// <param name="runs">The runs in the ledger.</param>
    /// <param name="work">The work of the runs.</param>
    /// <param name="workspaces">The extracted backups.</param>
    /// <param name="files">Where the backups are stored.</param>
    /// <param name="locks">Keeps two changes of one source apart.</param>
    /// <param name="session">The YesSql session.</param>
    /// <param name="clock">The clock.</param>
    /// <param name="options">The options.</param>
    public MoodleSourceService(
        IMoodleSourceStore sources,
        IImportRunStore runs,
        IMoodleRunStore work,
        MoodleSourceWorkspaces workspaces,
        IContentTransferFileStore files,
        IDistributedLock locks,
        ISession session,
        IClock clock,
        IOptions<MoodleMoveOptions> options)
    {
        _sources = sources;
        _runs = runs;
        _work = work;
        _workspaces = workspaces;
        _files = files;
        _locks = locks;
        _session = session;
        _clock = clock;
        _options = options.Value;
    }

    /// <inheritdoc/>
    public async Task<MoodleSource> CreateAsync(string title, string userId, CancellationToken cancellationToken = default)
    {
        var now = _clock.UtcNow;
        var source = new MoodleSource
        {
            ItemId = UniqueId.GenerateId(),
            Title = title?.Trim(),
            UserId = userId,
            CreatedUtc = now,
            ModifiedUtc = now,
        };

        await _sources.CreateAsync(source, cancellationToken);
        await _session.SaveChangesAsync(cancellationToken);

        return source;
    }

    /// <inheritdoc/>
    public async Task<MoodleSourceResult> AddFileAsync(string sourceId, string name, Stream content, CancellationToken cancellationToken = default)
    {
        ArgumentException.ThrowIfNullOrEmpty(name);
        ArgumentNullException.ThrowIfNull(content);

        var hash = Convert.ToHexStringLower(await SHA256.HashDataAsync(content, cancellationToken));
        content.Position = 0;

        var fileId = UniqueId.GenerateId();

        // Reading the backup takes the longest and touches nothing of the source yet, so it is done before the lock.
        if (await _workspaces.ExtractAsync(sourceId, fileId, content, cancellationToken) is { } refused)
        {
            return new MoodleSourceResult { Error = refused.Error, ErrorDetail = refused.ErrorDetail };
        }

        var file = new MoodleSourceFile { Id = fileId, Name = Path.GetFileName(name), Size = content.Length, Hash = hash };
        var result = await ChangeAsync(sourceId, source => AddAsync(source, file, content), cancellationToken);

        if (!result.Succeeded)
        {
            _workspaces.Remove(sourceId, fileId);
        }

        return result;
    }

    /// <inheritdoc/>
    public Task<MoodleSourceResult> RemoveFileAsync(string sourceId, string fileId, CancellationToken cancellationToken = default)
        => ChangeAsync(
            sourceId,
            async source =>
            {
                if (source.Files.FirstOrDefault(file => file.Id == fileId) is not { } file)
                {
                    return new MoodleSourceResult { Error = MoodleSourceErrors.NotFound };
                }

                source.Files.Remove(file);

                if (source.Files.Count == 0)
                {
                    // The next backup says which site it is, which may be another one.
                    source.SiteKey = null;
                    source.WwwRoot = null;
                    source.Release = null;
                }

                await SaveAsync(source, cancellationToken);
                await _files.TryDeleteFileAsync(file.StoredPath);
                _workspaces.Remove(sourceId, fileId);

                return new MoodleSourceResult { File = file };
            },
            cancellationToken);

    /// <inheritdoc/>
    public Task<MoodleSourceResult> DeleteAsync(string sourceId, CancellationToken cancellationToken = default)
        => ChangeAsync(
            sourceId,
            async source =>
            {
                await _sources.DeleteAsync(source, cancellationToken);
                await _session.SaveChangesAsync(cancellationToken);

                foreach (var file in source.Files)
                {
                    await _files.TryDeleteFileAsync(file.StoredPath);
                }

                _workspaces.Remove(sourceId);

                return new MoodleSourceResult();
            },
            cancellationToken);

    private async Task<MoodleSourceResult> AddAsync(MoodleSource source, MoodleSourceFile file, Stream content)
    {
        if (source.Files.Count >= _options.MaximumFiles)
        {
            return new MoodleSourceResult { Error = MoodleSourceErrors.TooManyFiles, ErrorDetail = _options.MaximumFiles.ToString(CultureInfo.InvariantCulture) };
        }

        if (source.Files.FirstOrDefault(other => other.Hash == file.Hash) is { } same)
        {
            return new MoodleSourceResult { Error = MoodleSourceErrors.AlreadyAdded, ErrorDetail = same.Name };
        }

        var inspected = _workspaces.Inspect(source.ItemId, file.Id);

        if (inspected.Source is not { } backup)
        {
            return new MoodleSourceResult { Error = inspected.Error, ErrorDetail = inspected.ErrorDetail };
        }

        if (source.SiteKey is not null && source.SiteKey != backup.SiteKey)
        {
            return new MoodleSourceResult { Error = MoodleBackupErrors.SeveralSites, ErrorDetail = backup.WwwRoot };
        }

        file.Course = backup.Courses[0];

        if (file.Course.People == MoodleCoursePeople.Anonymized)
        {
            return new MoodleSourceResult { Error = MoodleSourceErrors.Anonymized, ErrorDetail = file.Course.FullName };
        }

        content.Position = 0;
        file.StoredPath = await _files.CreateFileFromStreamAsync($"moodle/{source.ItemId}/{file.Id}.mbz", content);

        source.SiteKey = backup.SiteKey;
        source.WwwRoot = backup.WwwRoot;
        source.Release = backup.Release;
        source.Title = string.IsNullOrEmpty(source.Title) ? backup.WwwRoot : source.Title;
        source.Files.Add(file);

        await SaveAsync(source, CancellationToken.None);

        return new MoodleSourceResult { File = file };
    }

    private async Task SaveAsync(MoodleSource source, CancellationToken cancellationToken)
    {
        source.ModifiedUtc = _clock.UtcNow;

        await _sources.UpdateAsync(source, cancellationToken);
        await _session.SaveChangesAsync(cancellationToken);
    }

    private async Task<MoodleSourceResult> ChangeAsync(string sourceId, Func<MoodleSource, Task<MoodleSourceResult>> change, CancellationToken cancellationToken)
    {
        ArgumentException.ThrowIfNullOrEmpty(sourceId);

        // Starting a run takes the same lock, so a run never begins while its source changes.
        var (locker, locked) = await _locks.TryAcquireLockAsync(MoodleRunService.LockName, _lockTimeout, _lockExpiration);

        if (!locked)
        {
            return new MoodleSourceResult { Error = MoodleSourceErrors.InUse };
        }

        await using (locker)
        {
            if (await _sources.FindByIdAsync(sourceId, cancellationToken) is not { } source)
            {
                return new MoodleSourceResult { Error = MoodleSourceErrors.NotFound };
            }

            return await IsInUseAsync(sourceId, cancellationToken)
                ? new MoodleSourceResult { Error = MoodleSourceErrors.InUse }
                : await change(source);
        }
    }

    private async Task<bool> IsInUseAsync(string sourceId, CancellationToken cancellationToken)
    {
        foreach (var run in (await _runs.GetOpenAsync(MoodleConstants.Importer, cancellationToken)).Concat(await _runs.GetOpenAsync(MoodleConstants.ComparisonImporter, cancellationToken)))
        {
            if ((await _work.FindAsync(run.ItemId, cancellationToken))?.SourceId == sourceId)
            {
                return true;
            }
        }

        return false;
    }
}
