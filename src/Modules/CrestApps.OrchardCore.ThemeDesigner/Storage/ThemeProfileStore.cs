using CrestApps.Core;
using CrestApps.OrchardCore.ThemeDesigner.Indexes;
using CrestApps.OrchardCore.ThemeDesigner.Models;
using OrchardCore.Documents;
using OrchardCore.Modules;
using YesSql;
using YesSql.Services;

namespace CrestApps.OrchardCore.ThemeDesigner.Storage;

/// <summary>
/// Keeps the profiles, their published versions and the versions of their items in the database, and the published
/// profile and the designers' choices in cached documents, because pages read those.
/// </summary>
internal sealed class ThemeProfileStore
{
    /// <summary>
    /// How many versions of an item, and how many published versions of a profile, are kept; older ones are deleted.
    /// </summary>
    public const int MaxVersions = 50;

    /// <summary>
    /// How many of the items that were taken out of a profile are listed.
    /// </summary>
    public const int MaxTakenOut = 200;

    private readonly ISession _session;
    private readonly IDocumentManager<ThemePublishedProfileDocument> _publishedManager;
    private readonly IDocumentManager<ThemeDesignUserStatesDocument> _statesManager;
    private readonly IClock _clock;

    // The shared cache gets a change once the request's changes are committed. Until then a later step of the same
    // request, such as an AI turn that saves a template into the profile it just made, reads what was saved here.
    private ThemePublishedProfileDocument _savedPublished;
    private ThemeDesignUserStatesDocument _savedStates;

    public ThemeProfileStore(
        ISession session,
        IDocumentManager<ThemePublishedProfileDocument> publishedManager,
        IDocumentManager<ThemeDesignUserStatesDocument> statesManager,
        IClock clock)
    {
        _session = session;
        _publishedManager = publishedManager;
        _statesManager = statesManager;
        _clock = clock;
    }

    /// <summary>
    /// Gets every profile. A caller that changes one saves it with <see cref="SaveAsync"/>.
    /// </summary>
    public async Task<IReadOnlyList<ThemeProfile>> ListAsync()
        => (await _session.Query<ThemeProfile, ThemeProfileIndex>(collection: ThemeDesignerStorage.CollectionName)
            .OrderBy(index => index.Name)
            .ListAsync()).ToArray();

    /// <summary>
    /// Gets a profile, or <see langword="null"/>.
    /// </summary>
    public Task<ThemeProfile> FindAsync(string profileId)
        => string.IsNullOrEmpty(profileId)
            ? Task.FromResult<ThemeProfile>(null)
            : _session.Query<ThemeProfile, ThemeProfileIndex>(index => index.ProfileId == profileId, collection: ThemeDesignerStorage.CollectionName).FirstOrDefaultAsync();

    /// <summary>
    /// Saves a profile. When someone else saved it since it was read, the request fails instead of losing their change.
    /// </summary>
    public Task SaveAsync(ThemeProfile profile)
        => _session.SaveAsync(profile, checkConcurrency: true, collection: ThemeDesignerStorage.CollectionName);

    /// <summary>
    /// Deletes a profile with all its versions.
    /// </summary>
    public async Task DeleteAsync(ThemeProfile profile)
    {
        var profileId = profile.ProfileId;

        foreach (var version in await QueryVersions(profileId).ListAsync())
        {
            _session.Delete(version, ThemeDesignerStorage.CollectionName);
        }

        foreach (var version in await _session.Query<ThemeProfileItemVersion, ThemeProfileItemVersionIndex>(index => index.ProfileId == profileId, collection: ThemeDesignerStorage.CollectionName).ListAsync())
        {
            _session.Delete(version, ThemeDesignerStorage.CollectionName);
        }

        _session.Delete(profile, ThemeDesignerStorage.CollectionName);
    }

    /// <summary>
    /// Gets whether this request published or unpublished something, which other requests don't see before it is committed.
    /// </summary>
    public bool HasChangedPublished
        => _savedPublished is not null;

    /// <summary>
    /// Gets the published profile, also as this request changed it, to read only. Its
    /// <see cref="ThemePublishedProfileDocument.ProfileId"/> is <see langword="null"/> when none is published.
    /// </summary>
    public Task<ThemePublishedProfileDocument> GetPublishedAsync()
        => _savedPublished is null ? _publishedManager.GetOrCreateImmutableAsync() : Task.FromResult(_savedPublished);

    /// <summary>
    /// Makes a version the published one, or publishes nothing when <paramref name="version"/> is
    /// <see langword="null"/>.
    /// </summary>
    public async Task SetPublishedAsync(ThemeProfile profile, ThemeProfileVersion version)
    {
        var document = await _publishedManager.GetOrCreateMutableAsync();

        document.ProfileId = profile?.ProfileId;
        document.ProfileName = profile?.Name;
        document.VersionId = version?.VersionId;
        document.Items = version?.Items.Select(item => item.Clone()).ToList() ?? [];

        await _publishedManager.UpdateAsync(document);
        _savedPublished = document;
    }

    /// <summary>
    /// Gives the published profile another name.
    /// </summary>
    public async Task RenamePublishedAsync(string name)
    {
        var document = await _publishedManager.GetOrCreateMutableAsync();
        document.ProfileName = name;
        await _publishedManager.UpdateAsync(document);
        _savedPublished = document;
    }

    /// <summary>
    /// Adds a published version of a profile, and deletes the oldest ones when there are too many.
    /// </summary>
    public async Task<ThemeProfileVersion> AddVersionAsync(ThemeProfile profile, string userName)
    {
        var latest = await QueryVersionIndex(profile.ProfileId).OrderByDescending(index => index.Number).FirstOrDefaultAsync();
        var version = new ThemeProfileVersion
        {
            VersionId = UniqueId.GenerateId(),
            ProfileId = profile.ProfileId,
            Number = (latest?.Number ?? 0) + 1,
            Items = profile.Items.Select(item => item.Clone()).ToList(),
            StarterDesign = profile.StarterDesign,
            PublishedUtc = _clock.UtcNow,
            PublishedBy = userName,
        };

        await _session.SaveAsync(version, collection: ThemeDesignerStorage.CollectionName);

        var oldestKept = version.Number - MaxVersions + 1;
        var profileId = profile.ProfileId;

        foreach (var old in await _session.Query<ThemeProfileVersion, ThemeProfileVersionIndex>(index => index.ProfileId == profileId && index.Number < oldestKept, collection: ThemeDesignerStorage.CollectionName).ListAsync())
        {
            _session.Delete(old, ThemeDesignerStorage.CollectionName);
        }

        return version;
    }

    /// <summary>
    /// Gets a published version, or <see langword="null"/>.
    /// </summary>
    public Task<ThemeProfileVersion> FindVersionAsync(string versionId)
        => string.IsNullOrEmpty(versionId)
            ? Task.FromResult<ThemeProfileVersion>(null)
            : _session.Query<ThemeProfileVersion, ThemeProfileVersionIndex>(index => index.VersionId == versionId, collection: ThemeDesignerStorage.CollectionName).FirstOrDefaultAsync();

    /// <summary>
    /// Lists the published versions of a profile, newest first, without their items.
    /// </summary>
    public async Task<(IReadOnlyList<ThemeProfileVersionIndex> Versions, int TotalCount)> ListVersionsAsync(string profileId, int skip, int take)
        => ((await QueryVersionIndex(profileId).OrderByDescending(index => index.Number).Skip(skip).Take(take).ListAsync()).ToArray(),
            await QueryVersionIndex(profileId).CountAsync());

    /// <summary>
    /// Keeps an item as it is now, and deletes its oldest versions when there are too many.
    /// </summary>
    public async Task AddItemVersionAsync(string profileId, ThemeProfileItem item, ThemeProfileItemVersionSource source)
    {
        var kept = item.Clone();

        // Rolling back works out what is served again, so that copy isn't kept.
        kept.Resource?.ServedContent = null;

        await _session.SaveAsync(new ThemeProfileItemVersion
        {
            VersionId = UniqueId.GenerateId(),
            ProfileId = profileId,
            Item = kept,
            Source = source,
            RecordedUtc = _clock.UtcNow,
            UserName = item.ModifiedBy,
        }, collection: ThemeDesignerStorage.CollectionName);

        var itemId = item.ItemId;
        var total = await QueryItemVersionIndex(profileId, itemId).CountAsync();

        if (total <= MaxVersions)
        {
            return;
        }

        var oldest = await _session.Query<ThemeProfileItemVersion, ThemeProfileItemVersionIndex>(index => index.ItemId == itemId && index.ProfileId == profileId, collection: ThemeDesignerStorage.CollectionName)
            .OrderBy(index => index.RecordedUtc)
            .ThenBy(index => index.Id)
            .Take(total - MaxVersions)
            .ListAsync();

        foreach (var version in oldest)
        {
            _session.Delete(version, ThemeDesignerStorage.CollectionName);
        }
    }

    /// <summary>
    /// Gets a version of an item, or <see langword="null"/>.
    /// </summary>
    public Task<ThemeProfileItemVersion> FindItemVersionAsync(string versionId)
        => string.IsNullOrEmpty(versionId)
            ? Task.FromResult<ThemeProfileItemVersion>(null)
            : _session.Query<ThemeProfileItemVersion, ThemeProfileItemVersionIndex>(index => index.VersionId == versionId, collection: ThemeDesignerStorage.CollectionName).FirstOrDefaultAsync();

    /// <summary>
    /// Lists the versions of an item, newest first, without their content.
    /// </summary>
    public async Task<(IReadOnlyList<ThemeProfileItemVersionIndex> Versions, int TotalCount)> ListItemVersionsAsync(string profileId, string itemId, int skip, int take)
        => ((await QueryItemVersionIndex(profileId, itemId)
                .OrderByDescending(index => index.RecordedUtc)
                .ThenByDescending(index => index.Id)
                .Skip(skip)
                .Take(take)
                .ListAsync()).ToArray(),
            await QueryItemVersionIndex(profileId, itemId).CountAsync());

    /// <summary>
    /// Lists the items a profile had and has no more, newest first, each as it was last saved.
    /// </summary>
    public async Task<IReadOnlyList<ThemeProfileItemVersion>> ListTakenOutAsync(ThemeProfile profile)
    {
        var profileId = profile.ProfileId;
        var present = profile.Items.Select(item => item.ItemId).ToHashSet(StringComparer.Ordinal);

        // One that only left out the site's own item has nothing to take back.
        var saves = await _session.QueryIndex<ThemeProfileItemVersionIndex>(index => index.ProfileId == profileId && index.Hidden == false, ThemeDesignerStorage.CollectionName).ListAsync();
        var newest = saves
            .Where(save => !present.Contains(save.ItemId))
            .GroupBy(save => save.ItemId, StringComparer.Ordinal)
            .Select(item => item.MaxBy(save => (save.RecordedUtc, save.Id)))
            .OrderByDescending(save => save.RecordedUtc)
            .Take(MaxTakenOut)
            .Select(save => save.VersionId)
            .ToArray();

        return newest.Length == 0
            ? []
            : (await _session.Query<ThemeProfileItemVersion, ThemeProfileItemVersionIndex>(index => index.VersionId.IsIn(newest), collection: ThemeDesignerStorage.CollectionName).ListAsync())
                .OrderByDescending(version => version.RecordedUtc)
                .ToArray();
    }

    /// <summary>
    /// Gets what a designer is doing, also as this request changed it, to read only.
    /// </summary>
    public async Task<ThemeDesignUserState> GetStateAsync(string userId)
        => string.IsNullOrEmpty(userId)
            ? null
            : (_savedStates ?? await _statesManager.GetOrCreateImmutableAsync()).Users.GetValueOrDefault(userId);

    /// <summary>
    /// Changes what a designer is doing.
    /// </summary>
    public async Task SetStateAsync(string userId, string currentProfileId, string previewProfileId)
    {
        // A recipe has no user.
        if (string.IsNullOrEmpty(userId))
        {
            return;
        }

        var state = await GetStateAsync(userId);

        if (state?.CurrentProfileId == currentProfileId && state?.PreviewProfileId == previewProfileId)
        {
            return;
        }

        var document = await _statesManager.GetOrCreateMutableAsync();

        document.Users[userId] = new ThemeDesignUserState { CurrentProfileId = currentProfileId, PreviewProfileId = previewProfileId };

        await _statesManager.UpdateAsync(document);
        _savedStates = document;
    }

    private IQuery<ThemeProfileVersion, ThemeProfileVersionIndex> QueryVersions(string profileId)
        => _session.Query<ThemeProfileVersion, ThemeProfileVersionIndex>(index => index.ProfileId == profileId, collection: ThemeDesignerStorage.CollectionName);

    private IQueryIndex<ThemeProfileVersionIndex> QueryVersionIndex(string profileId)
        => _session.QueryIndex<ThemeProfileVersionIndex>(index => index.ProfileId == profileId, ThemeDesignerStorage.CollectionName);

    private IQueryIndex<ThemeProfileItemVersionIndex> QueryItemVersionIndex(string profileId, string itemId)
        => _session.QueryIndex<ThemeProfileItemVersionIndex>(index => index.ItemId == itemId && index.ProfileId == profileId, ThemeDesignerStorage.CollectionName);
}
