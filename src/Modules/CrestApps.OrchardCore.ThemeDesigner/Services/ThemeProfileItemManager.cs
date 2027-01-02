using CrestApps.OrchardCore.SiteResources.Models;
using CrestApps.OrchardCore.ThemeDesigner.Models;
using CrestApps.OrchardCore.ThemeDesigner.Storage;
using Microsoft.Extensions.Localization;
using OrchardCore.ResourceManagement;

namespace CrestApps.OrchardCore.ThemeDesigner.Services;

internal sealed class ThemeProfileItemManager : IThemeProfileItemManager
{
    private readonly ThemeDesignAccess _access;
    private readonly ThemeProfileStore _store;
    private readonly ThemeProfileEditor _editor;
    private readonly ThemeSiteItems _siteItems;
    private readonly ThemeDesignChecks _checks;
    private readonly IThemeShapeExplorer _shapeExplorer;
    private readonly IResourceManager _resourceManager;
    private readonly IEnumerable<IThemeProfileItemHandler> _handlers;

    internal readonly IStringLocalizer S;

    public ThemeProfileItemManager(
        ThemeDesignAccess access,
        ThemeProfileStore store,
        ThemeProfileEditor editor,
        ThemeSiteItems siteItems,
        ThemeDesignChecks checks,
        IThemeShapeExplorer shapeExplorer,
        IResourceManager resourceManager,
        IEnumerable<IThemeProfileItemHandler> handlers,
        IStringLocalizer<ThemeProfileItemManager> stringLocalizer)
    {
        _access = access;
        _store = store;
        _editor = editor;
        _siteItems = siteItems;
        _checks = checks;
        _shapeExplorer = shapeExplorer;
        _resourceManager = resourceManager;
        _handlers = handlers;
        S = stringLocalizer;
    }

    /// <inheritdoc />
    public Task<IReadOnlyList<ThemeProfileItemSource>> ListSourcesAsync(CancellationToken cancellationToken = default)
        => _access.ListSourcesAsync();

    /// <inheritdoc />
    public Task<bool> CanManageAsync(string kind, CancellationToken cancellationToken = default)
        => _access.CanManageAsync(kind);

    /// <inheritdoc />
    public async Task<IReadOnlyList<ThemeProfileItemRow>> ListAsync(string profileId, string search = null, string kind = null, ThemeProfileItemShow show = ThemeProfileItemShow.All, CancellationToken cancellationToken = default)
    {
        // Without a profile, only what the site has of its own is listed.
        if (!await _access.CanDesignAsync() ||
            (string.IsNullOrEmpty(profileId) ? new ThemeProfile() : await _store.FindAsync(profileId, cancellationToken)) is not { } profile)
        {
            return [];
        }

        search = search?.Trim();

        var content = new ThemeProfileContent(profile.Items);
        var site = await _siteItems.GetAsync(cancellationToken);
        var published = await GetLastPublishedAsync(profile);
        var themes = await _shapeExplorer.GetActiveThemesAsync(cancellationToken);
        var manageable = (await _access.ListSourcesAsync()).Select(source => source.Name).ToHashSet(StringComparer.Ordinal);
        var changesMissing = await _access.CanChangeItemsOfMissingFeaturesAsync();
        var all = show == ThemeProfileItemShow.TakenOut
            ? (await _store.ListTakenOutAsync(profile, cancellationToken)).Select(version => CreateRow(version.Item, isInProfile: false, isOnSite: false))
            : content.Items
                .Select(item => CreateRow(item, isInProfile: true, isOnSite: site.Find(item.Kind, item.Name) is not null))
                .Concat(site.Items
                    .Where(item => content.Find(item.Kind, item.Name) is null)
                    .Select(item => CreateRow(item, isInProfile: false, isOnSite: true)));

        var rows = all
            .Where(row => kind is null || row.Item.Kind == kind)
            .Where(row => show switch
            {
                ThemeProfileItemShow.Profile => row.IsInProfile,
                ThemeProfileItemShow.Changed => row.Status is not null,
                ThemeProfileItemShow.Site => !row.IsInProfile,
                _ => true,
            })
            .Where(row => string.IsNullOrEmpty(search) ||
                row.Item.Name?.Contains(search, StringComparison.OrdinalIgnoreCase) == true ||
                row.Item.Description?.Contains(search, StringComparison.OrdinalIgnoreCase) == true)
            .ToArray();
        var listing = new ThemeProfileListingContext(content, rows);

        foreach (var handler in _handlers)
        {
            await handler.ListingAsync(listing, cancellationToken);
        }

        return rows
            .OrderByDescending(row => row.IsInProfile)
            .ThenBy(row => row.Source?.Order ?? int.MaxValue)
            .ThenBy(row => row.Order)
            .ThenBy(row => row.Item.Name, StringComparer.OrdinalIgnoreCase)
            .ToArray();

        ThemeProfileItemRow CreateRow(ThemeProfileItem item, bool isInProfile, bool isOnSite)
            => new()
            {
                ProfileId = profileId,
                Item = item.Clone(),
                Source = _access.GetSource(item.Kind),
                IsInProfile = isInProfile,
                IsOnSite = isOnSite,
                Status = isInProfile && published is not null ? GetStatus(profile, item, published) : null,
                Notice = GetNotice(item, themes),
                CanManage = manageable.Contains(item.Kind),
                CanTakeOut = isInProfile && (manageable.Contains(item.Kind) || (changesMissing && _access.GetSource(item.Kind) is null)),
            };
    }

    /// <inheritdoc />
    public async Task<ThemeListPage<ThemeProfileItemRow>> ListPageAsync(string profileId, string search, string kind, ThemeProfileItemShow show, int page, int pageSize, CancellationToken cancellationToken = default)
    {
        var rows = await ListAsync(profileId, search, kind, show, cancellationToken);

        // Taking out the last item of the last page leaves that page empty.
        var last = Math.Max(1, (rows.Count + pageSize - 1) / pageSize);

        return new ThemeListPage<ThemeProfileItemRow>(rows.Skip((Math.Clamp(page, 1, last) - 1) * pageSize).Take(pageSize).ToArray(), rows.Count);
    }

    /// <inheritdoc />
    public async Task<IReadOnlyList<ThemeProfileItemRow>> GetRowsAsync(string profileId, IReadOnlyCollection<string> keys, CancellationToken cancellationToken = default)
    {
        var wanted = keys.ToHashSet(StringComparer.OrdinalIgnoreCase);

        return (await ListAsync(profileId, cancellationToken: cancellationToken)).Where(row => wanted.Contains(row.Key)).ToArray();
    }

    /// <inheritdoc />
    public async Task<int> CountSiteItemsAsync(CancellationToken cancellationToken = default)
        => await _access.CanDesignAsync() ? (await _siteItems.GetAsync(cancellationToken)).Items.Count : 0;

    /// <inheritdoc />
    public async Task<ThemeProfileItem> GetAsync(string profileId, string itemId, CancellationToken cancellationToken = default)
        => (await FindAsync(profileId, itemId)).Item is { } item && await _access.CanManageAsync(item.Kind)
            ? item.Clone()
            : null;

    /// <inheritdoc />
    public async Task<ThemeProfileItem> GetSiteItemAsync(string kind, string name, CancellationToken cancellationToken = default)
        => await _access.CanManageAsync(kind) ? (await _siteItems.GetAsync(cancellationToken)).Find(kind, name)?.Clone() : null;

    /// <inheritdoc />
    public async Task<ThemeProfileItem> GetPublishedAsync(string profileId, string itemId, CancellationToken cancellationToken = default)
        => await FindAsync(profileId, itemId) is { Item: { } current } found &&
            await GetLastPublishedAsync(found.Profile) is { } published &&
            FindPublished(found.Profile, current, published) is { } item &&
            await _access.CanManageAsync(item.Kind)
                ? item.Clone()
                : null;

    /// <inheritdoc />
    public async Task<ThemeDesignResult> SaveAsync(string profileId, ThemeProfileItem item, string revision = null, CancellationToken cancellationToken = default)
    {
        ArgumentNullException.ThrowIfNull(item);

        if (await _access.GetRefusalAsync(item.Kind) is { } refusal)
        {
            return ThemeDesignResult.Failed(refusal);
        }

        if (await _store.FindAsync(profileId, cancellationToken) is not { } profile)
        {
            return ProfileNotFound();
        }

        var existing = profile.Items.Find(other => other.ItemId == item.ItemId);

        if (!string.IsNullOrEmpty(revision) && existing?.Revision != revision)
        {
            return ThemeDesignResult.Conflict(existing is null
                ? S["Someone took '{0}' out of the profile after you opened it. Save again to add it back.", item.Name]
                : S["{0} changed '{1}' after you opened it. Compare with their version before you save again, because that replaces it.", existing.ModifiedBy, existing.Name]);
        }

        return await _editor.ApplyAsync(profile, [item.Clone()], [], ThemeProfileItemVersionSource.Saved);
    }

    /// <inheritdoc />
    public async Task<ThemeDesignResult> RemoveAsync(string profileId, string itemId, CancellationToken cancellationToken = default)
    {
        var (profile, item) = await FindAsync(profileId, itemId);

        return item is null
            ? ItemNotFound()
            : await _editor.ApplyAsync(profile, [], [itemId], ThemeProfileItemVersionSource.Saved);
    }

    /// <inheritdoc />
    public async Task<ThemeDesignResult> RevertAsync(string profileId, string itemId, CancellationToken cancellationToken = default)
    {
        var (profile, item) = await FindAsync(profileId, itemId);

        if (item is null)
        {
            return ItemNotFound();
        }

        if (await GetLastPublishedAsync(profile) is not { } published)
        {
            return NeverPublished(profile);
        }

        return FindPublished(profile, item, published) is { } before
            ? await _editor.PutBackAsync(profile, before, ThemeProfileItemVersionSource.RolledBack)
            : await _editor.ApplyAsync(profile, [], [itemId], ThemeProfileItemVersionSource.RolledBack);
    }

    /// <inheritdoc />
    public async Task<ThemeDesignResult> RevertAllAsync(string profileId, CancellationToken cancellationToken = default)
    {
        if (await _store.FindAsync(profileId, cancellationToken) is not { } profile)
        {
            return ProfileNotFound();
        }

        return await GetLastPublishedAsync(profile) is { } published
            ? await _editor.ReplaceAllAsync(profile, published.Items, ThemeProfileItemVersionSource.RolledBack)
            : NeverPublished(profile);
    }

    /// <inheritdoc />
    public async Task<ThemeDesignResult> CopyFromSiteAsync(string profileId, string kind, string name, CancellationToken cancellationToken = default)
    {
        if (await _access.GetRefusalAsync(kind) is { } refusal)
        {
            return ThemeDesignResult.Failed(refusal);
        }

        if (await _store.FindAsync(profileId, cancellationToken) is not { } profile)
        {
            return ProfileNotFound();
        }

        if ((await _siteItems.GetAsync(cancellationToken)).Find(kind, name)?.Clone() is not { } copy)
        {
            return ThemeDesignResult.Failed(S["The site has no '{0}' of its own.", name]);
        }

        var existing = new ThemeProfileContent(profile.Items).Find(kind, name);

        if (existing is { Hidden: false })
        {
            return ThemeDesignResult.Failed(S["This profile has a '{0}' already.", name]);
        }

        copy.ItemId = existing?.ItemId;

        return await _editor.ApplyAsync(profile, [copy], [], ThemeProfileItemVersionSource.Copied);
    }

    /// <inheritdoc />
    public async Task<ThemeDesignResult> HideAsync(string profileId, string kind, string name, CancellationToken cancellationToken = default)
    {
        if (await _access.GetRefusalAsync(kind) is { } refusal)
        {
            return ThemeDesignResult.Failed(refusal);
        }

        if (await _store.FindAsync(profileId, cancellationToken) is not { } profile)
        {
            return ProfileNotFound();
        }

        if ((await _siteItems.GetAsync(cancellationToken)).Find(kind, name) is not { } siteItem)
        {
            return ThemeDesignResult.Failed(S["The site has no '{0}' of its own.", name]);
        }

        return await _editor.ApplyAsync(
            profile,
            [
                new ThemeProfileItem
                {
                    ItemId = new ThemeProfileContent(profile.Items).Find(kind, name)?.ItemId,
                    Kind = siteItem.Kind,
                    Name = siteItem.Name,
                    Hidden = true,
                },
            ],
            [],
            ThemeProfileItemVersionSource.Saved);
    }

    /// <inheritdoc />
    public async Task<ThemeDesignResult> RemoveFromSiteAsync(string kind, string name, CancellationToken cancellationToken = default)
    {
        if (await _access.GetRefusalAsync(kind) is { } refusal)
        {
            return ThemeDesignResult.Failed(refusal);
        }

        var site = await _siteItems.GetAsync(cancellationToken);

        if (site.Find(kind, name) is not { } item)
        {
            return ThemeDesignResult.Failed(S["The site has no '{0}' of its own.", name]);
        }

        // It must not break the site as it is shown now, nor any profile that would be shown later.
        var remaining = new ThemeProfileContent(site.Items.Where(other => other != item));
        var profiles = (await _store.ListAsync(cancellationToken)).Select(profile => new ThemeProfileContent(profile.Items));
        var errors = profiles
            .Append((await _store.GetPublishedAsync(cancellationToken)).Content)
            .Append(ThemeProfileContent.Empty)
            .SelectMany(profile => new ThemeDesignItemSet(remaining, profile).GetTemplatesBrokenSince([new ThemeDesignItemSet(site, profile)], [], _resourceManager))
            .Select(_checks.Describe)
            .Distinct(StringComparer.Ordinal)
            .ToArray();

        if (errors.Length > 0)
        {
            return ThemeDesignResult.Failed(errors);
        }

        await _siteItems.RemoveAsync(item, cancellationToken);

        return ThemeDesignResult.Success();
    }

    /// <inheritdoc />
    public async Task<ThemeVersionPage<ThemeProfileItemVersionSummary>> ListVersionsAsync(string profileId, string itemId, int skip, int take, CancellationToken cancellationToken = default)
    {
        var (profile, item) = await FindAsync(profileId, itemId);

        if (profile is null)
        {
            return null;
        }

        var (versions, total) = await _store.ListItemVersionsAsync(profileId, itemId, skip, take, cancellationToken);

        // An item that was taken out of the profile keeps its history, so it can be taken back.
        var kind = item?.Kind ?? (versions.Count > 0 ? (await _store.FindItemVersionAsync(versions[0].VersionId, cancellationToken))?.Item.Kind : null);

        if (!await _access.CanManageAsync(kind))
        {
            return null;
        }

        var fingerprint = item?.GetFingerprint();
        var current = versions.FirstOrDefault(version => version.Fingerprint == fingerprint);

        return new ThemeVersionPage<ThemeProfileItemVersionSummary>(
            versions.Select(version => new ThemeProfileItemVersionSummary
            {
                VersionId = version.VersionId,
                ProfileId = version.ProfileId,
                ItemId = version.ItemId,
                Name = version.Name,
                Hidden = version.Hidden,
                Length = version.Length,
                RecordedUtc = DateTime.SpecifyKind(version.RecordedUtc, DateTimeKind.Utc),
                UserName = version.UserName,
                Source = Enum.TryParse<ThemeProfileItemVersionSource>(version.Source, out var source) ? source : default,
                IsCurrent = skip == 0 && version == current,
            }).ToArray(),
            total);
    }

    /// <inheritdoc />
    public async Task<ThemeProfileItemVersion> GetVersionAsync(string versionId, CancellationToken cancellationToken = default)
        => await _store.FindItemVersionAsync(versionId, cancellationToken) is { } version && await _access.CanManageAsync(version.Item.Kind)
            ? version
            : null;

    /// <inheritdoc />
    public async Task<ThemeDesignResult> RollBackAsync(string versionId, CancellationToken cancellationToken = default)
    {
        if (await _store.FindItemVersionAsync(versionId, cancellationToken) is not { } version)
        {
            return ThemeDesignResult.Failed(S["There is no such version."]);
        }

        return await _store.FindAsync(version.ProfileId, cancellationToken) is { } profile
            ? await _editor.PutBackAsync(profile, version.Item, ThemeProfileItemVersionSource.RolledBack)
            : ProfileNotFound();
    }

    private async Task<(ThemeProfile Profile, ThemeProfileItem Item)> FindAsync(string profileId, string itemId)
    {
        var profile = await _store.FindAsync(profileId);

        return (profile, profile?.Items.Find(item => item.ItemId == itemId));
    }

    private async Task<ThemeProfileContent> GetLastPublishedAsync(ThemeProfile profile)
    {
        if (profile.LastPublishedVersionId is null)
        {
            return null;
        }

        var published = await _store.GetPublishedAsync();

        return published.VersionId == profile.LastPublishedVersionId
            ? published.Content
            : await _store.FindVersionAsync(profile.LastPublishedVersionId) is { } version ? new ThemeProfileContent(version.Items) : null;
    }

    // One that was taken out and added again by the same name has another identifier, and is still a change to the
    // published one.
    private ThemeProfileItem FindPublished(ThemeProfile profile, ThemeProfileItem item, ThemeProfileContent published)
        => published.FindById(item.ItemId) ??
            (_access.GetSource(item.Kind)?.HasUniqueNames == true &&
                published.Find(item.Kind, item.Name) is { } sameName &&
                !profile.Items.Exists(other => other.ItemId == sameName.ItemId)
                    ? sameName
                    : null);

    private ThemeDesignChangeStatus? GetStatus(ThemeProfile profile, ThemeProfileItem item, ThemeProfileContent published)
        => FindPublished(profile, item, published) is not { } before
            ? ThemeDesignChangeStatus.Added
            : before.GetFingerprint() == item.GetFingerprint() ? null : ThemeDesignChangeStatus.Changed;

    private ThemeDesignItemNotice GetNotice(ThemeProfileItem item, ActiveThemes themes)
    {
        if (_access.GetSource(item.Kind) is null)
        {
            return ThemeDesignItemNotice.UnknownKind;
        }

        if (item.Hidden || item.Resource is not { } resource)
        {
            return ThemeDesignItemNotice.None;
        }

        if (!resource.Enabled)
        {
            return ThemeDesignItemNotice.TurnedOff;
        }

        var isUsed = (resource.Target != SiteResourceTarget.Admin && resource.IsForTheme(themes?.SiteThemeId)) ||
            (resource.Target != SiteResourceTarget.Frontend && resource.IsForTheme(themes?.AdminThemeId));

        return isUsed ? ThemeDesignItemNotice.None : ThemeDesignItemNotice.OtherTheme;
    }

    private ThemeDesignResult ProfileNotFound()
        => ThemeDesignResult.Failed(S["There is no such profile. Someone may have deleted it."]);

    private ThemeDesignResult ItemNotFound()
        => ThemeDesignResult.Failed(S["The profile doesn't have that item. Someone may have taken it out."]);

    private ThemeDesignResult NeverPublished(ThemeProfile profile)
        => ThemeDesignResult.Failed(S["'{0}' was never published, so there is nothing to go back to. An item's history has its earlier versions.", profile.Name]);
}
