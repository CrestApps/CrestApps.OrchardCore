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
    /// <param name="cancellationToken">The token to monitor for cancellation requests.</param>
    Task<IReadOnlyList<ThemeProfileItemSource>> ListSourcesAsync(CancellationToken cancellationToken = default);

    /// <summary>
    /// Gets whether the user may change items of a kind.
    /// </summary>
    /// <param name="kind">The kind.</param>
    /// <param name="cancellationToken">The token to monitor for cancellation requests.</param>
    Task<bool> CanManageAsync(string kind, CancellationToken cancellationToken = default);

    /// <summary>
    /// Lists the items of a profile, and what the site has of its own underneath.
    /// </summary>
    /// <param name="profileId">The identifier of the profile, or <see langword="null"/> for only the site's own.</param>
    /// <param name="search">Text the name or description must contain, or <see langword="null"/> for all.</param>
    /// <param name="kind">The kind to list, or <see langword="null"/> for all.</param>
    /// <param name="show">Which items to list.</param>
    /// <param name="cancellationToken">The token to monitor for cancellation requests.</param>
    Task<IReadOnlyList<ThemeProfileItemRow>> ListAsync(string profileId, string search = null, string kind = null, ThemeProfileItemShow show = ThemeProfileItemShow.All, CancellationToken cancellationToken = default);

    /// <summary>
    /// Lists a page of what <see cref="ListAsync"/> lists. A page past the last one is the last one.
    /// </summary>
    /// <param name="profileId">The identifier of the profile, or <see langword="null"/> for only the site's own.</param>
    /// <param name="search">Text the name or description must contain, or <see langword="null"/> for all.</param>
    /// <param name="kind">The kind to list, or <see langword="null"/> for all.</param>
    /// <param name="show">Which items to list.</param>
    /// <param name="page">The page, the first one being 1.</param>
    /// <param name="pageSize">How many items a page has.</param>
    /// <param name="cancellationToken">The token to monitor for cancellation requests.</param>
    Task<ThemeListPage<ThemeProfileItemRow>> ListPageAsync(string profileId, string search, string kind, ThemeProfileItemShow show, int page, int pageSize, CancellationToken cancellationToken = default);

    /// <summary>
    /// Gets the rows with these keys, in the order of <see cref="ListAsync"/>. A key that isn't found is left out.
    /// </summary>
    /// <param name="profileId">The identifier of the profile.</param>
    /// <param name="keys">The keys of the rows.</param>
    /// <param name="cancellationToken">The token to monitor for cancellation requests.</param>
    Task<IReadOnlyList<ThemeProfileItemRow>> GetRowsAsync(string profileId, IReadOnlyCollection<string> keys, CancellationToken cancellationToken = default);

    /// <summary>
    /// Counts what the site has of its own, made outside the profiles.
    /// </summary>
    /// <param name="cancellationToken">The token to monitor for cancellation requests.</param>
    Task<int> CountSiteItemsAsync(CancellationToken cancellationToken = default);

    /// <summary>
    /// Gets a copy of an item of a profile, or <see langword="null"/>.
    /// </summary>
    /// <param name="profileId">The identifier of the profile.</param>
    /// <param name="itemId">The identifier of the item.</param>
    /// <param name="cancellationToken">The token to monitor for cancellation requests.</param>
    Task<ThemeProfileItem> GetAsync(string profileId, string itemId, CancellationToken cancellationToken = default);

    /// <summary>
    /// Gets a copy of what the site has of its own by a name, or <see langword="null"/>.
    /// </summary>
    /// <param name="kind">The kind.</param>
    /// <param name="name">The name.</param>
    /// <param name="cancellationToken">The token to monitor for cancellation requests.</param>
    Task<ThemeProfileItem> GetSiteItemAsync(string kind, string name, CancellationToken cancellationToken = default);

    /// <summary>
    /// Gets a copy of an item as it was when its profile was last published, or <see langword="null"/>.
    /// </summary>
    /// <param name="profileId">The identifier of the profile.</param>
    /// <param name="itemId">The identifier of the item.</param>
    /// <param name="cancellationToken">The token to monitor for cancellation requests.</param>
    Task<ThemeProfileItem> GetPublishedAsync(string profileId, string itemId, CancellationToken cancellationToken = default);

    /// <summary>
    /// Adds an item to a profile, or changes the one with the same identifier.
    /// </summary>
    /// <param name="profileId">The identifier of the profile.</param>
    /// <param name="item">The item.</param>
    /// <param name="revision">The revision of the item the change was started from. When someone changed it since, the
    /// result is a conflict and nothing is saved. <see langword="null"/> saves in any case.</param>
    /// <param name="cancellationToken">The token to monitor for cancellation requests.</param>
    /// <returns>The result, with the identifier of the item.</returns>
    Task<ThemeDesignResult> SaveAsync(string profileId, ThemeProfileItem item, string revision = null, CancellationToken cancellationToken = default);

    /// <summary>
    /// Takes an item out of a profile.
    /// </summary>
    /// <param name="profileId">The identifier of the profile.</param>
    /// <param name="itemId">The identifier of the item.</param>
    /// <param name="cancellationToken">The token to monitor for cancellation requests.</param>
    Task<ThemeDesignResult> RemoveAsync(string profileId, string itemId, CancellationToken cancellationToken = default);

    /// <summary>
    /// Takes an item back to how it was when its profile was last published, or out of the profile when it wasn't in it.
    /// </summary>
    /// <param name="profileId">The identifier of the profile.</param>
    /// <param name="itemId">The identifier of the item.</param>
    /// <param name="cancellationToken">The token to monitor for cancellation requests.</param>
    Task<ThemeDesignResult> RevertAsync(string profileId, string itemId, CancellationToken cancellationToken = default);

    /// <summary>
    /// Takes all the items of a profile back to how they were when it was last published.
    /// </summary>
    /// <param name="profileId">The identifier of the profile.</param>
    /// <param name="cancellationToken">The token to monitor for cancellation requests.</param>
    Task<ThemeDesignResult> RevertAllAsync(string profileId, CancellationToken cancellationToken = default);

    /// <summary>
    /// Copies what the site has of its own into a profile, to change it there.
    /// </summary>
    /// <param name="profileId">The identifier of the profile.</param>
    /// <param name="kind">The kind.</param>
    /// <param name="name">The name.</param>
    /// <param name="cancellationToken">The token to monitor for cancellation requests.</param>
    /// <returns>The result, with the identifier of the new item.</returns>
    Task<ThemeDesignResult> CopyFromSiteAsync(string profileId, string kind, string name, CancellationToken cancellationToken = default);

    /// <summary>
    /// Makes a profile leave out what the site has of its own by a name, so the theme's own is used.
    /// </summary>
    /// <param name="profileId">The identifier of the profile.</param>
    /// <param name="kind">The kind.</param>
    /// <param name="name">The name.</param>
    /// <param name="cancellationToken">The token to monitor for cancellation requests.</param>
    Task<ThemeDesignResult> HideAsync(string profileId, string kind, string name, CancellationToken cancellationToken = default);

    /// <summary>
    /// Deletes what the site has of its own by a name. This changes the site for everyone at once.
    /// </summary>
    /// <param name="kind">The kind.</param>
    /// <param name="name">The name.</param>
    /// <param name="cancellationToken">The token to monitor for cancellation requests.</param>
    Task<ThemeDesignResult> RemoveFromSiteAsync(string kind, string name, CancellationToken cancellationToken = default);

    /// <summary>
    /// Lists the versions of an item, newest first.
    /// </summary>
    /// <param name="profileId">The identifier of the profile.</param>
    /// <param name="itemId">The identifier of the item.</param>
    /// <param name="skip">How many to skip.</param>
    /// <param name="take">How many to list.</param>
    /// <param name="cancellationToken">The token to monitor for cancellation requests.</param>
    Task<ThemeVersionPage<ThemeProfileItemVersionSummary>> ListVersionsAsync(string profileId, string itemId, int skip, int take, CancellationToken cancellationToken = default);

    /// <summary>
    /// Gets a version of an item, or <see langword="null"/>.
    /// </summary>
    /// <param name="versionId">The identifier of the version.</param>
    /// <param name="cancellationToken">The token to monitor for cancellation requests.</param>
    Task<ThemeProfileItemVersion> GetVersionAsync(string versionId, CancellationToken cancellationToken = default);

    /// <summary>
    /// Rolls an item back to one of its versions, in its profile only.
    /// </summary>
    /// <param name="versionId">The identifier of the version.</param>
    /// <param name="cancellationToken">The token to monitor for cancellation requests.</param>
    /// <returns>The result, with the identifier of the item.</returns>
    Task<ThemeDesignResult> RollBackAsync(string versionId, CancellationToken cancellationToken = default);
}
