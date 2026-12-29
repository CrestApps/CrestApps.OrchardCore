using CrestApps.OrchardCore.ThemeDesigner.Models;

namespace CrestApps.OrchardCore.ThemeDesigner.Services;

/// <summary>
/// Changes the items of a profile. Nothing here changes what visitors see, except
/// <see cref="RemoveFromSiteAsync"/>. Every method checks what the signed-in user may do.
/// </summary>
public interface IThemeProfileItemManager
{
    /// <summary>
    /// Lists the kinds of items the user may add.
    /// </summary>
    Task<IReadOnlyList<ThemeProfileItemSource>> ListSourcesAsync();

    /// <summary>
    /// Gets whether the user may change items of a kind.
    /// </summary>
    /// <param name="kind">The kind.</param>
    Task<bool> CanManageAsync(string kind);

    /// <summary>
    /// Lists the items of a profile, and what the site has of its own underneath.
    /// </summary>
    /// <param name="profileId">The identifier of the profile, or <see langword="null"/> for only the site's own.</param>
    /// <param name="search">Text the name or description must contain, or <see langword="null"/> for all.</param>
    /// <param name="kind">The kind to list, or <see langword="null"/> for all.</param>
    /// <param name="show">Which items to list.</param>
    Task<IReadOnlyList<ThemeProfileItemRow>> ListAsync(string profileId, string search = null, string kind = null, ThemeProfileItemShow show = ThemeProfileItemShow.All);

    /// <summary>
    /// Counts what the site has of its own, made outside the profiles.
    /// </summary>
    Task<int> CountSiteItemsAsync();

    /// <summary>
    /// Gets a copy of an item of a profile, or <see langword="null"/>.
    /// </summary>
    /// <param name="profileId">The identifier of the profile.</param>
    /// <param name="itemId">The identifier of the item.</param>
    Task<ThemeProfileItem> GetAsync(string profileId, string itemId);

    /// <summary>
    /// Gets a copy of what the site has of its own by a name, or <see langword="null"/>.
    /// </summary>
    /// <param name="kind">The kind.</param>
    /// <param name="name">The name.</param>
    Task<ThemeProfileItem> GetSiteItemAsync(string kind, string name);

    /// <summary>
    /// Gets a copy of an item as it was when its profile was last published, or <see langword="null"/>.
    /// </summary>
    /// <param name="profileId">The identifier of the profile.</param>
    /// <param name="itemId">The identifier of the item.</param>
    Task<ThemeProfileItem> GetPublishedAsync(string profileId, string itemId);

    /// <summary>
    /// Adds an item to a profile, or changes the one with the same identifier.
    /// </summary>
    /// <param name="profileId">The identifier of the profile.</param>
    /// <param name="item">The item.</param>
    /// <param name="revision">The revision of the item the change was started from. When someone changed it since, the
    /// result is a conflict and nothing is saved. <see langword="null"/> saves in any case.</param>
    /// <returns>The result, with the identifier of the item.</returns>
    Task<ThemeDesignResult> SaveAsync(string profileId, ThemeProfileItem item, string revision = null);

    /// <summary>
    /// Saves several items of a profile, all or nothing.
    /// </summary>
    /// <param name="profileId">The identifier of the profile.</param>
    /// <param name="items">The new state of the items. When one isn't in the profile as its <see cref="ThemeProfileItem.Revision"/> says, nothing is saved.</param>
    Task<ThemeDesignResult> SaveAllAsync(string profileId, IReadOnlyCollection<ThemeProfileItem> items);

    /// <summary>
    /// Takes an item out of a profile.
    /// </summary>
    /// <param name="profileId">The identifier of the profile.</param>
    /// <param name="itemId">The identifier of the item.</param>
    Task<ThemeDesignResult> RemoveAsync(string profileId, string itemId);

    /// <summary>
    /// Takes an item back to how it was when its profile was last published, or out of the profile when it wasn't in it.
    /// </summary>
    /// <param name="profileId">The identifier of the profile.</param>
    /// <param name="itemId">The identifier of the item.</param>
    Task<ThemeDesignResult> RevertAsync(string profileId, string itemId);

    /// <summary>
    /// Takes all the items of a profile back to how they were when it was last published.
    /// </summary>
    /// <param name="profileId">The identifier of the profile.</param>
    Task<ThemeDesignResult> RevertAllAsync(string profileId);

    /// <summary>
    /// Copies what the site has of its own into a profile, to change it there.
    /// </summary>
    /// <param name="profileId">The identifier of the profile.</param>
    /// <param name="kind">The kind.</param>
    /// <param name="name">The name.</param>
    /// <returns>The result, with the identifier of the new item.</returns>
    Task<ThemeDesignResult> CopyFromSiteAsync(string profileId, string kind, string name);

    /// <summary>
    /// Makes a profile leave out what the site has of its own by a name, so the theme's own is used.
    /// </summary>
    /// <param name="profileId">The identifier of the profile.</param>
    /// <param name="kind">The kind.</param>
    /// <param name="name">The name.</param>
    Task<ThemeDesignResult> HideAsync(string profileId, string kind, string name);

    /// <summary>
    /// Deletes what the site has of its own by a name. This changes the site for everyone at once.
    /// </summary>
    /// <param name="kind">The kind.</param>
    /// <param name="name">The name.</param>
    Task<ThemeDesignResult> RemoveFromSiteAsync(string kind, string name);

    /// <summary>
    /// Lists the versions of an item, newest first.
    /// </summary>
    /// <param name="profileId">The identifier of the profile.</param>
    /// <param name="itemId">The identifier of the item.</param>
    /// <param name="skip">How many to skip.</param>
    /// <param name="take">How many to list.</param>
    Task<ThemeVersionPage<ThemeProfileItemVersionSummary>> ListVersionsAsync(string profileId, string itemId, int skip, int take);

    /// <summary>
    /// Gets a version of an item, or <see langword="null"/>.
    /// </summary>
    /// <param name="versionId">The identifier of the version.</param>
    Task<ThemeProfileItemVersion> GetVersionAsync(string versionId);

    /// <summary>
    /// Rolls an item back to one of its versions, in its profile only.
    /// </summary>
    /// <param name="versionId">The identifier of the version.</param>
    /// <returns>The result, with the identifier of the item.</returns>
    Task<ThemeDesignResult> RollBackAsync(string versionId);
}
