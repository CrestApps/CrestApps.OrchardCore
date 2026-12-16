using System.Security.Claims;
using CrestApps.OrchardCore.Roles.Core;
using OrchardCore.ContentManagement;
using OrchardCore.ContentManagement.Metadata;

namespace CrestApps.OrchardCore.ContentAccessControl.Services;

/// <summary>
/// Loads content items by id for a template, leaving out the restricted ones the reader may not open: the ids are
/// checked against <c>ContentAccessRoleIndex</c> in one query before anything is loaded (a published item of a
/// restricted type with no row yet is left out too), and each item loaded is checked against its own roles. Items of
/// types that aren't restricted come back as the content manager returns them, whatever content permission the reader
/// holds.
/// </summary>
internal sealed class ContentAccessReadableItems
{
    private readonly IContentManager _contentManager;
    private readonly IContentDefinitionManager _contentDefinitionManager;
    private readonly IContentAccessQueryFilter _filter;

    public ContentAccessReadableItems(IContentManager contentManager, IContentDefinitionManager contentDefinitionManager, IContentAccessQueryFilter filter)
    {
        _contentManager = contentManager;
        _contentDefinitionManager = contentDefinitionManager;
        _filter = filter;
    }

    /// <summary>
    /// The published items with these ids that the reader may open, in the order given.
    /// </summary>
    /// <param name="contentItemIds">The content item ids.</param>
    /// <returns>The items.</returns>
    public async Task<List<ContentItem>> GetAsync(IReadOnlyCollection<string> contentItemIds)
    {
        var reader = _filter.GetReader();
        var hidden = await _filter.GetHiddenAsync(contentItemIds, reader);
        var allowed = new List<ContentItem>();

        foreach (var item in await _contentManager.GetAsync(contentItemIds.Where(id => !hidden.Contains(id)), null))
        {
            if (item is not null && await IsReadableAsync(item, reader, _contentDefinitionManager))
            {
                allowed.Add(item);
            }
        }

        return allowed;
    }

    /// <summary>
    /// The published item with this id, or <see langword="null"/> when there is none or the reader may not open it.
    /// </summary>
    /// <param name="contentItemId">The content item id.</param>
    /// <returns>The item, or <see langword="null"/>.</returns>
    public async Task<ContentItem> GetAsync(string contentItemId)
    {
        if (string.IsNullOrEmpty(contentItemId))
        {
            return null;
        }

        return (await GetAsync([contentItemId])).FirstOrDefault();
    }

    /// <summary>
    /// The version with this id (a draft included), or <see langword="null"/> when there is none or the reader may not
    /// open it: both its own roles and those of the item's published version must let the reader in.
    /// </summary>
    /// <param name="contentItemVersionId">The content item version id.</param>
    /// <returns>The version, or <see langword="null"/>.</returns>
    public async Task<ContentItem> GetVersionAsync(string contentItemVersionId)
    {
        if (string.IsNullOrEmpty(contentItemVersionId))
        {
            return null;
        }

        return await CheckVersionAsync(await _contentManager.GetVersionAsync(contentItemVersionId));
    }

    /// <summary>
    /// The latest version of the item with this id (a draft included), or <see langword="null"/> when there is none or
    /// the reader may not open it, by the rule of <see cref="GetVersionAsync"/>.
    /// </summary>
    /// <param name="contentItemId">The content item id.</param>
    /// <returns>The latest version, or <see langword="null"/>.</returns>
    public async Task<ContentItem> GetLatestAsync(string contentItemId)
    {
        if (string.IsNullOrEmpty(contentItemId))
        {
            return null;
        }

        return await CheckVersionAsync(await _contentManager.GetAsync(contentItemId, VersionOptions.Latest));
    }

    // A version, a draft included, when both its own roles and those of the item's published version let the reader in.
    private async Task<ContentItem> CheckVersionAsync(ContentItem version)
    {
        if (version is null)
        {
            return null;
        }

        var reader = _filter.GetReader();

        if ((await _filter.GetHiddenAsync([version.ContentItemId], reader)).Count > 0 || !await IsReadableAsync(version, reader, _contentDefinitionManager))
        {
            return null;
        }

        return version;
    }

    /// <summary>
    /// The rule of every surface for a loaded item: kept when its type isn't restricted, no role is picked on it, the
    /// reader sees everything, or the reader is in one of its roles.
    /// </summary>
    /// <param name="contentItem">The item.</param>
    /// <param name="reader">The reader.</param>
    /// <param name="contentDefinitionManager">The content definition manager.</param>
    /// <returns>Whether the reader may open it.</returns>
    public static async Task<bool> IsReadableAsync(ContentItem contentItem, ClaimsPrincipal reader, IContentDefinitionManager contentDefinitionManager)
    {
        if (ContentAccessRoles.SeesEverything(reader))
        {
            return true;
        }

        var roles = await ContentAccessRestriction.GetRoleNamesAsync(contentItem, contentDefinitionManager);

        return roles.Count == 0 || ContentAccessRoles.IsInAnyRole(reader, roles);
    }
}
