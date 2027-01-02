using CrestApps.Core;
using CrestApps.OrchardCore.ThemeDesigner.Indexes;
using CrestApps.OrchardCore.ThemeDesigner.Models;
using OrchardCore.Documents;
using OrchardCore.Modules;
using YesSql;
using YesSql.Services;

namespace CrestApps.OrchardCore.ThemeDesigner.Storage;

/// <summary>
/// Keeps the profiles, their published versions, the versions of their items and what each designer is doing in the database,
/// and the published profile in a cached document, because every page reads that one.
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
    private readonly IClock _clock;

    // The shared cache gets a change once the request's changes are committed. Until then a later step of the same
    // request, such as an AI turn that saves a template into the profile it just made, reads what was saved here.
    private ThemePublishedProfileDocument _savedPublished;

    public ThemeProfileStore(
        ISession session,
        IDocumentManager<ThemePublishedProfileDocument> publishedManager,
        IClock clock)
    {
        _session = session;
        _publishedManager = publishedManager;
        _clock = clock;
    }

    /// <summary>
    /// Gets every profile. A caller that changes one saves it with <see cref="SaveAsync"/>.
    /// </summary>
    public async Task<IReadOnlyList<ThemeProfile>> ListAsync(CancellationToken cancellationToken = default)
        => (await _session.Query<ThemeProfile, ThemeProfileIndex>(collection: ThemeDesignerStorage.CollectionName)
            .OrderBy(index => index.Name)
            .ListAsync(cancellationToken)).ToArray();

    /// <summary>
    /// Gets a profile, or <see langword="null"/>.
    /// </summary>
    public Task<ThemeProfile> FindAsync(string profileId, CancellationToken cancellationToken = default)
        => string.IsNullOrEmpty(profileId)
            ? Task.FromResult<ThemeProfile>(null)
            : _session.Query<ThemeProfile, ThemeProfileIndex>(index => index.ProfileId == profileId, collection: ThemeDesignerStorage.CollectionName).FirstOrDefaultAsync(cancellationToken);

    /// <summary>
    /// Saves a profile. When someone else saved it since it was read, the request fails instead of losing their change.
    /// </summary>
    public Task SaveAsync(ThemeProfile profile, CancellationToken cancellationToken = default)
        => _session.SaveAsync(profile, checkConcurrency: true, collection: ThemeDesignerStorage.CollectionName, cancellationToken: cancellationToken);

    /// <summary>
    /// Deletes a profile with all its versions.
    /// </summary>
    public async Task DeleteAsync(ThemeProfile profile, CancellationToken cancellationToken = default)
    {
        var profileId = profile.ProfileId;

        foreach (var version in await QueryVersions(profileId).ListAsync(cancellationToken))
        {
            _session.Delete(version, ThemeDesignerStorage.CollectionName);
        }

        foreach (var version in await _session.Query<ThemeProfileItemVersion, ThemeProfileItemVersionIndex>(index => index.ProfileId == profileId, collection: ThemeDesignerStorage.CollectionName).ListAsync(cancellationToken))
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
    public Task<ThemePublishedProfileDocument> GetPublishedAsync(CancellationToken cancellationToken = default)
        => _savedPublished is null ? _publishedManager.GetOrCreateImmutableAsync() : Task.FromResult(_savedPublished);

    /// <summary>
    /// Makes a version the published one, or publishes nothing when <paramref name="version"/> is
    /// <see langword="null"/>.
    /// </summary>
    public async Task SetPublishedAsync(ThemeProfile profile, ThemeProfileVersion version, CancellationToken cancellationToken = default)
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
    public async Task RenamePublishedAsync(string name, CancellationToken cancellationToken = default)
    {
        var document = await _publishedManager.GetOrCreateMutableAsync();
        document.ProfileName = name;
        await _publishedManager.UpdateAsync(document);
        _savedPublished = document;
    }

    /// <summary>
    /// Adds a published version of a profile, and deletes the oldest ones when there are too many.
    /// </summary>
    public async Task<ThemeProfileVersion> AddVersionAsync(ThemeProfile profile, string userName, CancellationToken cancellationToken = default)
    {
        var latest = await QueryVersionIndex(profile.ProfileId).OrderByDescending(index => index.Number).FirstOrDefaultAsync(cancellationToken);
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

        await _session.SaveAsync(version, collection: ThemeDesignerStorage.CollectionName, cancellationToken: cancellationToken);

        var oldestKept = version.Number - MaxVersions + 1;
        var profileId = profile.ProfileId;

        foreach (var old in await _session.Query<ThemeProfileVersion, ThemeProfileVersionIndex>(index => index.ProfileId == profileId && index.Number < oldestKept, collection: ThemeDesignerStorage.CollectionName).ListAsync(cancellationToken))
        {
            _session.Delete(old, ThemeDesignerStorage.CollectionName);
        }

        return version;
    }

    /// <summary>
    /// Gets a published version, or <see langword="null"/>.
    /// </summary>
    public Task<ThemeProfileVersion> FindVersionAsync(string versionId, CancellationToken cancellationToken = default)
        => string.IsNullOrEmpty(versionId)
            ? Task.FromResult<ThemeProfileVersion>(null)
            : _session.Query<ThemeProfileVersion, ThemeProfileVersionIndex>(index => index.VersionId == versionId, collection: ThemeDesignerStorage.CollectionName).FirstOrDefaultAsync(cancellationToken);

    /// <summary>
    /// Lists the published versions of a profile, newest first, without their items.
    /// </summary>
    public async Task<(IReadOnlyList<ThemeProfileVersionIndex> Versions, int TotalCount)> ListVersionsAsync(string profileId, int skip, int take, CancellationToken cancellationToken = default)
        => ((await QueryVersionIndex(profileId).OrderByDescending(index => index.Number).Skip(skip).Take(take).ListAsync(cancellationToken)).ToArray(),
            await QueryVersionIndex(profileId).CountAsync(cancellationToken));

    /// <summary>
    /// Keeps an item as it is now, and deletes its oldest versions when there are too many.
    /// </summary>
    public async Task AddItemVersionAsync(string profileId, ThemeProfileItem item, ThemeProfileItemVersionSource source, CancellationToken cancellationToken = default)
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
        }, collection: ThemeDesignerStorage.CollectionName, cancellationToken: cancellationToken);

        var itemId = item.ItemId;
        var total = await QueryItemVersionIndex(profileId, itemId).CountAsync(cancellationToken);

        if (total <= MaxVersions)
        {
            return;
        }

        var oldest = await _session.Query<ThemeProfileItemVersion, ThemeProfileItemVersionIndex>(index => index.ItemId == itemId && index.ProfileId == profileId, collection: ThemeDesignerStorage.CollectionName)
            .OrderBy(index => index.RecordedUtc)
            .ThenBy(index => index.Id)
            .Take(total - MaxVersions)
            .ListAsync(cancellationToken);

        foreach (var version in oldest)
        {
            _session.Delete(version, ThemeDesignerStorage.CollectionName);
        }
    }

    /// <summary>
    /// Gets a version of an item, or <see langword="null"/>.
    /// </summary>
    public Task<ThemeProfileItemVersion> FindItemVersionAsync(string versionId, CancellationToken cancellationToken = default)
        => string.IsNullOrEmpty(versionId)
            ? Task.FromResult<ThemeProfileItemVersion>(null)
            : _session.Query<ThemeProfileItemVersion, ThemeProfileItemVersionIndex>(index => index.VersionId == versionId, collection: ThemeDesignerStorage.CollectionName).FirstOrDefaultAsync(cancellationToken);

    /// <summary>
    /// Lists the versions of an item, newest first, without their content.
    /// </summary>
    public async Task<(IReadOnlyList<ThemeProfileItemVersionIndex> Versions, int TotalCount)> ListItemVersionsAsync(string profileId, string itemId, int skip, int take, CancellationToken cancellationToken = default)
        => ((await QueryItemVersionIndex(profileId, itemId)
                .OrderByDescending(index => index.RecordedUtc)
                .ThenByDescending(index => index.Id)
                .Skip(skip)
                .Take(take)
                .ListAsync(cancellationToken)).ToArray(),
            await QueryItemVersionIndex(profileId, itemId).CountAsync(cancellationToken));

    /// <summary>
    /// Lists the items a profile had and has no more, newest first, each as it was last saved.
    /// </summary>
    public async Task<IReadOnlyList<ThemeProfileItemVersion>> ListTakenOutAsync(ThemeProfile profile, CancellationToken cancellationToken = default)
    {
        var profileId = profile.ProfileId;
        var present = profile.Items.Select(item => item.ItemId).ToHashSet(StringComparer.Ordinal);

        // One that only left out the site's own item has nothing to take back.
        var saves = await _session.QueryIndex<ThemeProfileItemVersionIndex>(index => index.ProfileId == profileId && index.Hidden == false, ThemeDesignerStorage.CollectionName).ListAsync(cancellationToken);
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
            : (await _session.Query<ThemeProfileItemVersion, ThemeProfileItemVersionIndex>(index => index.VersionId.IsIn(newest), collection: ThemeDesignerStorage.CollectionName).ListAsync(cancellationToken))
                .OrderByDescending(version => version.RecordedUtc)
                .ToArray();
    }

    /// <summary>
    /// Gets what a designer is doing, also as this request changed it, to read only.
    /// </summary>
    public Task<ThemeDesignUserState> GetStateAsync(string userId, CancellationToken cancellationToken = default)
        => string.IsNullOrEmpty(userId)
            ? Task.FromResult<ThemeDesignUserState>(null)
            : QueryStates(userId).FirstOrDefaultAsync(cancellationToken);

    /// <summary>
    /// Changes what a designer is doing. The last of two changes at once is the one that stays, and neither fails: nobody
    /// loses work by it.
    /// </summary>
    public async Task SetStateAsync(string userId, string currentProfileId, string previewProfileId, CancellationToken cancellationToken = default)
    {
        // A recipe has no user.
        if (string.IsNullOrEmpty(userId))
        {
            return;
        }

        var states = (await QueryStates(userId).ListAsync(cancellationToken)).ToArray();
        var state = states.FirstOrDefault();

        if (state?.CurrentProfileId == currentProfileId && state?.PreviewProfileId == previewProfileId)
        {
            return;
        }

        // Two first pages opened at once each add one.
        foreach (var other in states.Skip(1))
        {
            _session.Delete(other, ThemeDesignerStorage.CollectionName);
        }

        state ??= new ThemeDesignUserState { UserId = userId };
        state.CurrentProfileId = currentProfileId;
        state.PreviewProfileId = previewProfileId;

        await _session.SaveAsync(state, collection: ThemeDesignerStorage.CollectionName, cancellationToken: cancellationToken);
    }

    private IQuery<ThemeDesignUserState, ThemeDesignUserStateIndex> QueryStates(string userId)
        => _session.Query<ThemeDesignUserState, ThemeDesignUserStateIndex>(index => index.UserId == userId, collection: ThemeDesignerStorage.CollectionName)
            .OrderByDescending(index => index.Id);

    private IQuery<ThemeProfileVersion, ThemeProfileVersionIndex> QueryVersions(string profileId)
        => _session.Query<ThemeProfileVersion, ThemeProfileVersionIndex>(index => index.ProfileId == profileId, collection: ThemeDesignerStorage.CollectionName);

    private IQueryIndex<ThemeProfileVersionIndex> QueryVersionIndex(string profileId)
        => _session.QueryIndex<ThemeProfileVersionIndex>(index => index.ProfileId == profileId, ThemeDesignerStorage.CollectionName);

    private IQueryIndex<ThemeProfileItemVersionIndex> QueryItemVersionIndex(string profileId, string itemId)
        => _session.QueryIndex<ThemeProfileItemVersionIndex>(index => index.ItemId == itemId && index.ProfileId == profileId, ThemeDesignerStorage.CollectionName);
}
