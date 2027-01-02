using System.Globalization;
using System.Security.Cryptography;
using CrestApps.Core;
using CrestApps.OrchardCore.Learning.Moodle.Core.Records;
using Microsoft.Extensions.Options;
using OrchardCore.Modules;
using YesSql;

namespace CrestApps.OrchardCore.Learning.Moodle.Core.Moves;

/// <summary>
/// Makes and changes the sources of runs.
/// </summary>
public sealed class MoodleSourceService : IMoodleSourceService
{
    private readonly IMoodleSourceStore _sources;
    private readonly MoodleSourceGuard _guard;
    private readonly MoodleSourceWorkspaces _workspaces;
    private readonly MoodleSourceFiles _files;
    private readonly ISession _session;
    private readonly IClock _clock;
    private readonly MoodleMoveOptions _options;

    /// <summary>
    /// Initializes a new instance of the <see cref="MoodleSourceService"/> class.
    /// </summary>
    /// <param name="sources">The sources.</param>
    /// <param name="guard">Lets one change at a time be made.</param>
    /// <param name="workspaces">The extracted backups.</param>
    /// <param name="files">The stored backups.</param>
    /// <param name="session">The database session.</param>
    /// <param name="clock">The clock.</param>
    /// <param name="options">The options of the move.</param>
    public MoodleSourceService(
        IMoodleSourceStore sources,
        MoodleSourceGuard guard,
        MoodleSourceWorkspaces workspaces,
        MoodleSourceFiles files,
        ISession session,
        IClock clock,
        IOptions<MoodleMoveOptions> options)
    {
        _sources = sources;
        _guard = guard;
        _workspaces = workspaces;
        _files = files;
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
        var result = await _guard.ChangeAsync(sourceId, source => AddAsync(source, file, content), cancellationToken);

        if (!result.Succeeded)
        {
            _workspaces.Remove(sourceId, fileId);
        }

        return result;
    }

    /// <inheritdoc/>
    public Task<MoodleSourceResult> RemoveFileAsync(string sourceId, string fileId, CancellationToken cancellationToken = default)
        => _guard.ChangeAsync(
            sourceId,
            async source =>
            {
                if (source.Files.FirstOrDefault(file => file.Id == fileId) is not { } file)
                {
                    return new MoodleSourceResult { Error = MoodleSourceErrors.NotFound };
                }

                source.Files.Remove(file);

                await _guard.SaveAsync(source, cancellationToken);
                await _files.DeleteAsync(file.StorageKey);
                _workspaces.Remove(sourceId, fileId);

                return new MoodleSourceResult { File = file };
            },
            cancellationToken);

    /// <inheritdoc/>
    public Task<MoodleSourceResult> DeleteAsync(string sourceId, CancellationToken cancellationToken = default)
        => _guard.ChangeAsync(
            sourceId,
            async source =>
            {
                await _sources.DeleteAsync(source, cancellationToken);
                await _session.SaveChangesAsync(cancellationToken);

                await _files.DeleteAsync(source);
                _workspaces.Remove(sourceId);

                return new MoodleSourceResult();
            },
            cancellationToken);

    private async Task<MoodleSourceResult> AddAsync(MoodleSource source, MoodleSourceFile file, Stream content)
    {
        if (source.Packages.Count > 0)
        {
            return new MoodleSourceResult { Error = MoodleSourceErrors.HasPackages };
        }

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
        file.StorageKey = $"{source.ItemId}/{file.Id}";
        await _files.SaveAsync(file.StorageKey, content);

        source.SiteKey = backup.SiteKey;
        source.WwwRoot = backup.WwwRoot;
        source.Release = backup.Release;
        source.Title = string.IsNullOrEmpty(source.Title) ? backup.WwwRoot : source.Title;
        source.Files.Add(file);
        source.FilesDeletedUtc = null;

        await _guard.SaveAsync(source, CancellationToken.None);

        return new MoodleSourceResult { File = file };
    }
}
