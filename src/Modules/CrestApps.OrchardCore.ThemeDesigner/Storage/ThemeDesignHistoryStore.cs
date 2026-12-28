using CrestApps.Core;
using CrestApps.OrchardCore.ThemeDesigner.Indexes;
using CrestApps.OrchardCore.ThemeDesigner.Models;
using CrestApps.OrchardCore.ThemeDesigner.Services;
using OrchardCore.Modules;
using YesSql;

namespace CrestApps.OrchardCore.ThemeDesigner.Storage;

/// <summary>
/// Keeps the versions of the templates and site resources that were live.
/// </summary>
internal sealed class ThemeDesignHistoryStore
{
    /// <summary>
    /// How many versions of one item are kept; older ones are deleted.
    /// </summary>
    public const int MaxVersions = 50;

    private readonly ISession _session;
    private readonly ThemeDesignAccess _access;
    private readonly IClock _clock;

    public ThemeDesignHistoryStore(
        ISession session,
        ThemeDesignAccess access,
        IClock clock)
    {
        _session = session;
        _access = access;
        _clock = clock;
    }

    /// <summary>
    /// Records that <paramref name="after"/> replaced <paramref name="before"/>. What was live is recorded too when it is
    /// not the newest version already: when the history starts, or when it was changed somewhere else.
    /// </summary>
    public async Task RecordAsync(ThemeDesignSnapshot before, ThemeDesignSnapshot after, ThemeDesignVersionSource source)
    {
        var latest = await FindLatestAsync(before.Kind, before.Name);

        if (latest is null)
        {
            await SaveAsync(before, ThemeDesignVersionSource.Original, known: false);
        }
        else if (latest.Fingerprint != before.Fingerprint)
        {
            await SaveAsync(before, ThemeDesignVersionSource.ChangedElsewhere, known: false);
        }

        if (after.Fingerprint != before.Fingerprint)
        {
            await SaveAsync(after, source, known: true);
        }

        await TrimAsync(before.Kind, before.Name);
    }

    /// <summary>
    /// Gets the newest version of an item, without its content.
    /// </summary>
    public Task<ThemeDesignVersionIndex> FindLatestAsync(ThemeDesignChangeKind kind, string name)
        => Query(kind, name)
            .OrderByDescending(index => index.RecordedUtc)
            .ThenByDescending(index => index.Id)
            .FirstOrDefaultAsync();

    /// <summary>
    /// Lists the versions of an item, newest first, without their content.
    /// </summary>
    public async Task<(IReadOnlyList<ThemeDesignVersionIndex> Versions, int TotalCount)> ListAsync(ThemeDesignChangeKind kind, string name, int skip, int take)
    {
        var total = await Query(kind, name).CountAsync();
        var versions = await Query(kind, name)
            .OrderByDescending(index => index.RecordedUtc)
            .ThenByDescending(index => index.Id)
            .Skip(skip)
            .Take(take)
            .ListAsync();

        return (versions.ToArray(), total);
    }

    /// <summary>
    /// Gets a version with its content.
    /// </summary>
    public Task<ThemeDesignVersion> GetAsync(string versionId)
        => string.IsNullOrEmpty(versionId)
            ? Task.FromResult<ThemeDesignVersion>(null)
            : _session.Query<ThemeDesignVersion, ThemeDesignVersionIndex>(index => index.VersionId == versionId, collection: ThemeDesignerStorage.CollectionName).FirstOrDefaultAsync();

    private IQueryIndex<ThemeDesignVersionIndex> Query(ThemeDesignChangeKind kind, string name)
    {
        var itemKey = ThemeDesignVersionIndex.GetItemKey(kind, name);

        return _session.QueryIndex<ThemeDesignVersionIndex>(index => index.ItemKey == itemKey, ThemeDesignerStorage.CollectionName);
    }

    private Task SaveAsync(ThemeDesignSnapshot snapshot, ThemeDesignVersionSource source, bool known)
    {
        var resource = snapshot.Resource?.Clone();

        // Restoring works out what is served again, so the copy isn't kept.
        resource?.ServedContent = null;

        return _session.SaveAsync(new ThemeDesignVersion
        {
            VersionId = UniqueId.GenerateId(),
            Kind = snapshot.Kind,
            Name = snapshot.Name,
            Removed = snapshot.Removed,
            Content = snapshot.Content,
            Description = snapshot.Description,
            Resource = resource,
            Fingerprint = snapshot.Fingerprint,
            Source = source,
            RecordedUtc = _clock.UtcNow,
            UserId = known ? _access.UserId : null,
            UserName = known ? _access.UserName : null,
        }, collection: ThemeDesignerStorage.CollectionName);
    }

    private async Task TrimAsync(ThemeDesignChangeKind kind, string name)
    {
        var itemKey = ThemeDesignVersionIndex.GetItemKey(kind, name);
        var total = await Query(kind, name).CountAsync();

        if (total <= MaxVersions)
        {
            return;
        }

        var oldest = await _session.Query<ThemeDesignVersion, ThemeDesignVersionIndex>(index => index.ItemKey == itemKey, collection: ThemeDesignerStorage.CollectionName)
            .OrderBy(index => index.RecordedUtc)
            .ThenBy(index => index.Id)
            .Take(total - MaxVersions)
            .ListAsync();

        foreach (var version in oldest)
        {
            _session.Delete(version, ThemeDesignerStorage.CollectionName);
        }
    }
}
