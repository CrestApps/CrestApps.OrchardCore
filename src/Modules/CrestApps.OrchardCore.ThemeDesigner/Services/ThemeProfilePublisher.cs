using CrestApps.OrchardCore.ThemeDesigner.Models;
using CrestApps.OrchardCore.ThemeDesigner.Storage;
using Microsoft.Extensions.Localization;
using OrchardCore.Environment.Cache;

namespace CrestApps.OrchardCore.ThemeDesigner.Services;

internal sealed class ThemeProfilePublisher : IThemeProfilePublisher
{
    private readonly ThemeDesignAccess _access;
    private readonly ThemeProfileStore _store;
    private readonly ThemeProfileEditor _editor;
    private readonly ThemeSiteItems _siteItems;
    private readonly IEnumerable<IThemeProfileItemHandler> _handlers;
    private readonly ITagCache _tagCache;

    internal readonly IStringLocalizer S;

    public ThemeProfilePublisher(
        ThemeDesignAccess access,
        ThemeProfileStore store,
        ThemeProfileEditor editor,
        ThemeSiteItems siteItems,
        IEnumerable<IThemeProfileItemHandler> handlers,
        ITagCache tagCache,
        IStringLocalizer<ThemeProfilePublisher> stringLocalizer)
    {
        _access = access;
        _store = store;
        _editor = editor;
        _siteItems = siteItems;
        _handlers = handlers;
        _tagCache = tagCache;
        S = stringLocalizer;
    }

    /// <inheritdoc />
    public async Task<ThemeProfilePublishPlan> GetPlanAsync(string profileId, CancellationToken cancellationToken = default)
    {
        return await _access.CanDesignAsync() && await _store.FindAsync(profileId, cancellationToken) is { } profile
            ? await CreatePlanAsync(profile, new ThemeProfileContent(profile.Items), profile.StarterDesign, checkPermissions: true)
            : null;
    }

    // The items are those of the profile, or those of a version that takes their place first.
    private async Task<ThemeProfilePublishPlan> CreatePlanAsync(ThemeProfile profile, ThemeProfileContent after, ThemeProfileStarterDesign starterDesign, bool checkPermissions)
    {
        var published = await _store.GetPublishedAsync();
        var changes = ThemeProfileComparer.Compare(published.Content, after, await _siteItems.GetAsync());
        var (errors, warnings) = await CheckAsync(published.Content, after, starterDesign, changes, checkPermissions);
        var state = await _store.GetStateAsync(_access.UserId);

        return new ThemeProfilePublishPlan
        {
            Profile = ThemeProfileManager.Summarize(profile, published.ProfileId, state, state?.CurrentProfileId),
            PublishedName = published.ProfileName,
            Changes = changes,
            Errors = errors,
            Warnings = warnings,
            Token = $"{profile.Revision}.{published.VersionId}",
        };
    }

    // Gets why visitors can't get what comes after instead of what they see now, and what of it they won't see.
    private async Task<(IReadOnlyList<string> Errors, IReadOnlyList<string> Warnings)> CheckAsync(ThemeProfileContent before, ThemeProfileContent after, ThemeProfileStarterDesign starterDesign, IEnumerable<ThemeProfileChange> changes, bool checkPermissions)
    {
        var context = new ThemeProfilePublishingContext(before, after)
        {
            ChecksPermissions = checkPermissions,
            StarterDesign = starterDesign,
        };

        if (checkPermissions)
        {
            context.Errors.AddRange(await _access.GetRefusalsAsync(changes.Select(change => change.Kind)));
        }

        foreach (var handler in _handlers)
        {
            await handler.PublishingAsync(context);
        }

        return (context.Errors.Distinct(StringComparer.Ordinal).ToArray(), context.Warnings.Distinct(StringComparer.Ordinal).ToArray());
    }

    /// <inheritdoc />
    public async Task<ThemeDesignResult> PublishAsync(string profileId, string token = null, CancellationToken cancellationToken = default)
    {
        if (await _access.GetRefusalAsync() is { } refusal)
        {
            return ThemeDesignResult.Failed(refusal);
        }

        if (await GetPlanAsync(profileId, cancellationToken) is not { } plan)
        {
            return ProfileNotFound();
        }

        if (token is not null && token != plan.Token)
        {
            return ThemeDesignResult.Failed(S["The profile, or what the site shows, changed after you opened this page. Look at the changes again, then publish."]);
        }

        if (plan.Errors.Count > 0)
        {
            return ThemeDesignResult.Failed(plan.Errors);
        }

        if (!plan.CanPublish)
        {
            return ThemeDesignResult.Failed(S["The site shows '{0}' as it is already.", plan.Profile.Name]);
        }

        return (await PublishAsync(await _store.FindAsync(profileId, cancellationToken))).WithWarnings(plan.Warnings);
    }

    /// <summary>
    /// Publishes a profile a recipe brought, which is checked like any other, but not against the permissions of a user.
    /// </summary>
    /// <param name="profile">The stored profile.</param>
    public async Task<ThemeDesignResult> PublishImportedAsync(ThemeProfile profile)
    {
        ArgumentNullException.ThrowIfNull(profile);

        var plan = await CreatePlanAsync(profile, new ThemeProfileContent(profile.Items), profile.StarterDesign, checkPermissions: false);

        if (plan.Errors.Count > 0)
        {
            return ThemeDesignResult.Failed(plan.Errors);
        }

        // Running the same recipe again changes nothing.
        return (plan.CanPublish ? await PublishAsync(profile) : ThemeDesignResult.Success(profile.ProfileId)).WithWarnings(plan.Warnings);
    }

    private async Task<ThemeDesignResult> PublishAsync(ThemeProfile profile)
    {
        var before = (await _store.GetPublishedAsync()).Content;
        var version = await _store.AddVersionAsync(profile, _access.UserName);

        profile.LastPublishedVersionId = version.VersionId;
        profile.LastPublishedUtc = version.PublishedUtc;
        profile.LastPublishedFingerprint = profile.GetFingerprint();

        await _store.SaveAsync(profile);
        await _store.SetPublishedAsync(profile, version);
        await SwitchedAsync(before, new ThemeProfileContent(version.Items));
        await StopPreviewAsync();

        return ThemeDesignResult.Success(profile.ProfileId);
    }

    /// <inheritdoc />
    public async Task<ThemeDesignResult> UnpublishAsync(CancellationToken cancellationToken = default)
    {
        if (await _access.GetRefusalAsync() is { } refusal)
        {
            return ThemeDesignResult.Failed(refusal);
        }

        var published = await _store.GetPublishedAsync(cancellationToken);

        if (string.IsNullOrEmpty(published.ProfileId))
        {
            return ThemeDesignResult.Failed(S["No profile is published."]);
        }

        // The site's own templates may ask for a stylesheet or script only the profile has.
        var before = published.Content;
        var changes = ThemeProfileComparer.Compare(before, ThemeProfileContent.Empty);

        var check = await CheckAsync(before, ThemeProfileContent.Empty, null, changes, checkPermissions: true);

        if (check.Errors.Count > 0)
        {
            return ThemeDesignResult.Failed(check.Errors);
        }

        await _store.SetPublishedAsync(null, null, cancellationToken);
        await SwitchedAsync(before, ThemeProfileContent.Empty);
        await StopPreviewAsync();

        return ThemeDesignResult.Success();
    }

    /// <inheritdoc />
    public async Task<ThemeVersionPage<ThemeProfileVersionSummary>> ListVersionsAsync(string profileId, int skip, int take, CancellationToken cancellationToken = default)
    {
        if (!await _access.CanDesignAsync() || await _store.FindAsync(profileId, cancellationToken) is null)
        {
            return null;
        }

        var live = (await _store.GetPublishedAsync(cancellationToken)).VersionId;
        var (versions, total) = await _store.ListVersionsAsync(profileId, skip, take, cancellationToken);

        return new ThemeVersionPage<ThemeProfileVersionSummary>(
            versions.Select(version => new ThemeProfileVersionSummary
            {
                VersionId = version.VersionId,
                ProfileId = version.ProfileId,
                Number = version.Number,
                ItemCount = version.ItemCount,
                PublishedUtc = DateTime.SpecifyKind(version.PublishedUtc, DateTimeKind.Utc),
                PublishedBy = version.PublishedBy,
                IsLive = version.VersionId == live,
            }).ToArray(),
            total);
    }

    /// <inheritdoc />
    public async Task<ThemeProfileVersion> GetVersionAsync(string versionId, CancellationToken cancellationToken = default)
        => await _access.CanDesignAsync() ? await _store.FindVersionAsync(versionId, cancellationToken) : null;

    /// <inheritdoc />
    public async Task<IReadOnlyList<ThemeProfileChange>> CompareAsync(ThemeProfileVersion version, CancellationToken cancellationToken = default)
    {
        ArgumentNullException.ThrowIfNull(version);

        return await _access.CanDesignAsync() && await _store.FindAsync(version.ProfileId, cancellationToken) is { } profile
            ? ThemeProfileComparer.Compare(new ThemeProfileContent(profile.Items), new ThemeProfileContent(version.Items))
            : [];
    }

    /// <inheritdoc />
    public async Task<ThemeDesignResult> RestoreAsync(string versionId, bool publish, CancellationToken cancellationToken = default)
    {
        if (await _access.GetRefusalAsync() is { } refusal)
        {
            return ThemeDesignResult.Failed(refusal);
        }

        if (await _store.FindVersionAsync(versionId, cancellationToken) is not { } version)
        {
            return VersionNotFound();
        }

        if (await _store.FindAsync(version.ProfileId, cancellationToken) is not { } profile)
        {
            return ProfileNotFound();
        }

        // What is in the way of publishing is found first, so a refusal leaves the profile as it was. What visitors won't see
        // of the version is worth knowing either way.
        var plan = await CreatePlanAsync(profile, new ThemeProfileContent(version.Items), version.StarterDesign, checkPermissions: true);

        if (publish && plan.Errors.Count > 0)
        {
            return ThemeDesignResult.Failed(plan.Errors);
        }

        var result = await _editor.ReplaceAllAsync(profile, version.Items, ThemeProfileItemVersionSource.Restored);

        if (!result.Succeeded)
        {
            return result;
        }

        // The values belong to the items, so the design can be applied again from where the version was.
        profile.StarterDesign = version.StarterDesign;
        await _store.SaveAsync(profile, cancellationToken);

        result = result.WithWarnings(plan.Warnings);

        if (!publish)
        {
            return result;
        }

        if (plan.CanPublish)
        {
            return await PublishAsync(profile.ProfileId, cancellationToken: cancellationToken);
        }

        // Everyone sees that version already, only the profile was different.
        await StopPreviewAsync();

        return result;
    }

    /// <inheritdoc />
    public async Task<ThemeDesignResult> RestoreItemAsync(string versionId, string itemId, CancellationToken cancellationToken = default)
    {
        if (await _access.GetRefusalAsync() is { } refusal)
        {
            return ThemeDesignResult.Failed(refusal);
        }

        if (await _store.FindVersionAsync(versionId, cancellationToken) is not { } version || version.Items.Find(item => item.ItemId == itemId) is not { } item)
        {
            return VersionNotFound();
        }

        return await _store.FindAsync(version.ProfileId, cancellationToken) is { } profile
            ? await _editor.PutBackAsync(profile, item, ThemeProfileItemVersionSource.Restored)
            : ProfileNotFound();
    }

    // A preview that stays on hides what the user just did: they would still see the profile they took down. Other people
    // keep theirs.
    private async Task StopPreviewAsync()
    {
        if (await _store.GetStateAsync(_access.UserId) is { PreviewProfileId: not null } state)
        {
            await _store.SetStateAsync(_access.UserId, state.CurrentProfileId, null);
        }
    }

    private async Task SwitchedAsync(ThemeProfileContent before, ThemeProfileContent after)
    {
        // Every server also does this for itself when it first sees the new version.
        await _tagCache.RemoveTagAsync(ThemeProfileContext.PublishedCacheTag);

        var context = new ThemeProfilePublishedContext(before, after);

        foreach (var handler in _handlers)
        {
            await handler.PublishedAsync(context);
        }
    }

    private ThemeDesignResult ProfileNotFound()
        => ThemeDesignResult.Failed(S["There is no such profile. Someone may have deleted it."]);

    private ThemeDesignResult VersionNotFound()
        => ThemeDesignResult.Failed(S["There is no such version."]);
}
