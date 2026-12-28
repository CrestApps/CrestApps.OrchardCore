using CrestApps.OrchardCore.SiteResources.Models;
using CrestApps.OrchardCore.ThemeDesigner.Models;
using CrestApps.OrchardCore.ThemeDesigner.Storage;

namespace CrestApps.OrchardCore.ThemeDesigner.Services;

/// <summary>
/// Lists the live templates and site resources merged with the signed-in user's draft.
/// </summary>
internal sealed class ThemeDesignOverview : IThemeDesignOverview
{
    private readonly ThemeDesignAccess _access;
    private readonly ThemeDesignDraftStore _draftStore;
    private readonly ThemeDesignLiveItems _liveItems;
    private readonly IThemeShapeExplorer _shapeExplorer;

    public ThemeDesignOverview(
        ThemeDesignAccess access,
        ThemeDesignDraftStore draftStore,
        ThemeDesignLiveItems liveItems,
        IThemeShapeExplorer shapeExplorer)
    {
        _access = access;
        _draftStore = draftStore;
        _liveItems = liveItems;
        _shapeExplorer = shapeExplorer;
    }

    /// <inheritdoc />
    public Task<bool> CanDesignAsync()
        => _access.CanDesignAsync();

    /// <inheritdoc />
    public async Task<IReadOnlyList<ThemeDesignChangeKind>> GetAddableKindsAsync()
    {
        var kinds = new List<ThemeDesignChangeKind>();

        foreach (var kind in Enum.GetValues<ThemeDesignChangeKind>())
        {
            if (await _access.GetRefusalAsync(kind) is null)
            {
                kinds.Add(kind);
            }
        }

        return kinds;
    }

    /// <inheritdoc />
    public async Task<IReadOnlyList<ThemeDesignItem>> ListAsync(string search = null, ThemeDesignItemType? type = null, ThemeDesignItemShow show = ThemeDesignItemShow.All)
    {
        var manageable = new HashSet<ThemeDesignChangeKind>();

        foreach (var kind in Enum.GetValues<ThemeDesignChangeKind>())
        {
            if (await _access.CanManageAsync(kind))
            {
                manageable.Add(kind);
            }
        }

        var live = await _liveItems.GetAsync();
        var draft = await _draftStore.GetAsync(_access.UserId);
        var themes = await _shapeExplorer.GetActiveThemesAsync();
        var items = new Dictionary<string, ThemeDesignItem>(StringComparer.OrdinalIgnoreCase);

        foreach (var snapshot in live.Items.Where(snapshot => manageable.Contains(snapshot.Kind)))
        {
            items[snapshot.Key] = ToItem(snapshot, live, themes, canManage: true);
        }

        foreach (var change in draft?.Templates ?? [])
        {
            Merge(ThemeDesignSnapshot.From(change), change.BaseFingerprint, change.ModifiedUtc);
        }

        foreach (var change in draft?.Resources ?? [])
        {
            Merge(ThemeDesignSnapshot.From(change), change.BaseFingerprint, change.ModifiedUtc);
        }

        search = search?.Trim();

        return items.Values
            .Where(item => type is null || item.Type == type)
            .Where(item => show switch
            {
                ThemeDesignItemShow.Draft => item.DraftStatus is not null,
                ThemeDesignItemShow.Live => item.IsLive,
                _ => true,
            })
            .Where(item => string.IsNullOrEmpty(search) ||
                item.Name.Contains(search, StringComparison.OrdinalIgnoreCase) ||
                item.Description?.Contains(search, StringComparison.OrdinalIgnoreCase) == true)
            .OrderBy(item => item.DraftStatus is null)
            .ThenBy(item => item.Type)
            .ThenBy(item => item.Name, StringComparer.OrdinalIgnoreCase)
            .ToArray();

        void Merge(ThemeDesignSnapshot change, string baseFingerprint, DateTime modifiedUtc)
        {
            var current = live.Get(change.Kind, change.Name);
            var item = ToItem(current.Removed ? change : current, live, themes, manageable.Contains(change.Kind));

            item.DraftStatus = change.Removed
                ? ThemeDesignChangeStatus.Removed
                : current.Removed ? ThemeDesignChangeStatus.Added : ThemeDesignChangeStatus.Changed;
            item.HasConflict = ThemeDesignPublisher.HasConflict(baseFingerprint, change, current);
            item.ModifiedUtc = modifiedUtc;

            if (!change.Removed)
            {
                item.Type = GetType(change);
                item.Resource = change.Resource;
                item.Description = change.Resource?.Description ?? change.Description ?? item.Description;
            }

            items[change.Key] = item;
        }
    }

    private ThemeDesignItem ToItem(ThemeDesignSnapshot snapshot, ThemeDesignItemSet live, ActiveThemes themes, bool canManage)
    {
        var current = live.Get(snapshot.Kind, snapshot.Name);

        return new ThemeDesignItem
        {
            Kind = snapshot.Kind,
            Type = GetType(snapshot),
            Name = snapshot.Name,
            Description = snapshot.Resource?.Description ?? snapshot.Description,
            IsLive = !current.Removed,
            Resource = snapshot.Resource,
            Notice = GetNotice(current, themes),
            ModifiedUtc = current.Resource?.ModifiedUtc ?? current.Resource?.CreatedUtc,
            CanManage = canManage,
        };
    }

    private ThemeDesignItemNotice GetNotice(ThemeDesignSnapshot live, ActiveThemes themes)
    {
        if (live.Removed)
        {
            return ThemeDesignItemNotice.None;
        }

        if (live.Resource is not { } resource)
        {
            return live.Kind == ThemeDesignChangeKind.AdminTemplate && !_access.IsAdminTemplatesEnabled
                ? ThemeDesignItemNotice.AdminTemplatesOff
                : ThemeDesignItemNotice.None;
        }

        if (!resource.Enabled)
        {
            return ThemeDesignItemNotice.TurnedOff;
        }

        return resource.IsOfferedTo(isAdmin: false, themes?.SiteThemeId) || resource.IsOfferedTo(isAdmin: true, themes?.AdminThemeId)
            ? ThemeDesignItemNotice.None
            : ThemeDesignItemNotice.OtherTheme;
    }

    private static ThemeDesignItemType GetType(ThemeDesignSnapshot snapshot)
        => snapshot.Kind switch
        {
            ThemeDesignChangeKind.AdminTemplate => ThemeDesignItemType.AdminTemplate,
            ThemeDesignChangeKind.SiteResource => snapshot.Resource?.Type == SiteResourceType.Script ? ThemeDesignItemType.Script : ThemeDesignItemType.Stylesheet,
            _ => ThemeDesignItemType.SiteTemplate,
        };
}
