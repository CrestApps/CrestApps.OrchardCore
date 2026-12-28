using CrestApps.OrchardCore.ThemeDesigner.Models;
using CrestApps.OrchardCore.ThemeDesigner.Storage;
using Microsoft.Extensions.Localization;

namespace CrestApps.OrchardCore.ThemeDesigner.Services;

/// <summary>
/// The earlier versions of the live templates and site resources, and bringing one back.
/// </summary>
internal sealed class ThemeDesignHistory : IThemeDesignHistory
{
    private readonly ThemeDesignAccess _access;
    private readonly ThemeDesignDraftStore _draftStore;
    private readonly ThemeDesignLiveItems _liveItems;
    private readonly ThemeDesignChecks _checks;
    private readonly ThemeDesignHistoryStore _store;

    internal readonly IStringLocalizer S;

    public ThemeDesignHistory(
        ThemeDesignAccess access,
        ThemeDesignDraftStore draftStore,
        ThemeDesignLiveItems liveItems,
        ThemeDesignChecks checks,
        ThemeDesignHistoryStore store,
        IStringLocalizer<ThemeDesignHistory> stringLocalizer)
    {
        _access = access;
        _draftStore = draftStore;
        _liveItems = liveItems;
        _checks = checks;
        _store = store;
        S = stringLocalizer;
    }

    /// <inheritdoc />
    public async Task<ThemeDesignHistoryPage> ListAsync(ThemeDesignChangeKind kind, string name, int skip, int take)
    {
        if (!await _access.CanManageAsync(kind))
        {
            return null;
        }

        var live = (await _liveItems.GetAsync()).Get(kind, name);
        var latest = await _store.FindLatestAsync(kind, name);
        var (versions, total) = await _store.ListAsync(kind, name, skip, take);

        return new ThemeDesignHistoryPage
        {
            TotalCount = total,
            IsLive = !live.Removed,
            ChangedElsewhere = latest is not null && latest.Fingerprint != live.Fingerprint,
            Versions = versions
                .Select(version => new ThemeDesignVersionSummary
                {
                    VersionId = version.VersionId,
                    Removed = version.Removed,
                    Source = Enum.TryParse<ThemeDesignVersionSource>(version.Source, out var source) ? source : ThemeDesignVersionSource.Original,

                    // The database doesn't keep the kind of a date, and one that isn't marked as UTC is shown as it is.
                    RecordedUtc = DateTime.SpecifyKind(version.RecordedUtc, DateTimeKind.Utc),
                    UserName = version.UserName,
                    Length = version.Length,
                    IsLive = version.VersionId == latest?.VersionId && version.Fingerprint == live.Fingerprint,
                })
                .ToArray(),
        };
    }

    /// <inheritdoc />
    public async Task<ThemeDesignVersion> GetAsync(string versionId)
    {
        var version = await _store.GetAsync(versionId);

        return version is not null && await _access.CanManageAsync(version.Kind) ? version : null;
    }

    /// <inheritdoc />
    public async Task<ThemeDesignResult> RestoreAsync(string versionId)
    {
        var version = await _store.GetAsync(versionId);

        if (version is null)
        {
            return ThemeDesignResult.Failed(S["This version is no longer in the history."]);
        }

        return await MakeLiveAsync(ThemeDesignSnapshot.From(version), ThemeDesignVersionSource.Restored, S["This version is already live."]);
    }

    /// <inheritdoc />
    public Task<ThemeDesignResult> RemoveAsync(ThemeDesignChangeKind kind, string name)
        => MakeLiveAsync(ThemeDesignSnapshot.Nothing(kind, name), ThemeDesignVersionSource.Removed, S["There is nothing live named '{0}' to remove.", name]);

    private async Task<ThemeDesignResult> MakeLiveAsync(ThemeDesignSnapshot target, ThemeDesignVersionSource source, string unchanged)
    {
        if (await _access.GetRefusalAsync(target.Kind) is { } refusal)
        {
            return ThemeDesignResult.Failed(refusal);
        }

        var items = await _liveItems.GetAsync();
        var live = items.Get(target.Kind, target.Name);

        if (live.Fingerprint == target.Fingerprint)
        {
            return ThemeDesignResult.Failed(unchanged);
        }

        // What was live once can still break the site now, for example when the stylesheet it asks for is gone.
        var errors = new List<string>();

        if (!target.Removed)
        {
            errors.AddRange(target.Resource is null
                ? _checks.CheckTemplate(target.Name, target.Content)
                : await _checks.CheckResourceAsync(target.Resource, items.With(target)));
        }

        errors.AddRange(_checks.GetBrokenTemplates(items, [target]).Select(_checks.Describe));

        // The designer's draft lies on top of what is live, so its templates may ask for what this takes away, and every
        // page they preview would fail. A resource the draft has its own copy of stays there.
        if (errors.Count == 0 && await _draftStore.GetAsync(_access.UserId) is { } draft)
        {
            var changes = ThemeDesignSnapshot.From(draft).ToArray();

            if (!changes.Any(change => string.Equals(change.Key, target.Key, StringComparison.OrdinalIgnoreCase)))
            {
                errors.AddRange(_checks.GetBrokenTemplates(items.With(changes), [target])
                    .Select(broken => DescribeDraftNeed(broken, target)));
            }
        }

        if (errors.Count > 0)
        {
            return ThemeDesignResult.Failed(errors);
        }

        await _store.RecordAsync(live, target, source);
        await _liveItems.ApplyAsync([target]);

        return ThemeDesignResult.Success();
    }

    // Says which change of the draft is in the way. Publishing that change is no way out, so the message doesn't offer it:
    // the live site would then need what the draft needs now.
    private string DescribeDraftNeed(ThemeDesignBrokenTemplate broken, ThemeDesignSnapshot target)
    {
        var template = broken.Template.Name;
        var resource = broken.Tag.Name;

        // The template is the one that would go live, and it asks for something the draft takes away.
        if (string.Equals(broken.Template.Key, target.Key, StringComparison.OrdinalIgnoreCase))
        {
            return broken.Tag.IsScript
                ? S["Your draft needs what is live now. This version of the template '{0}' asks for the script '{1}', which your draft takes away. Drop the change to '{1}' from your draft first.", template, resource]
                : S["Your draft needs what is live now. This version of the template '{0}' asks for the stylesheet '{1}', which your draft takes away. Drop the change to '{1}' from your draft first.", template, resource];
        }

        return broken.Tag.IsScript
            ? S["Your draft needs what is live now. The template '{0}' in your draft asks for the script '{1}'. Edit that template so it no longer asks for it, or drop it from your draft first.", template, resource]
            : S["Your draft needs what is live now. The template '{0}' in your draft asks for the stylesheet '{1}'. Edit that template so it no longer asks for it, or drop it from your draft first.", template, resource];
    }
}
