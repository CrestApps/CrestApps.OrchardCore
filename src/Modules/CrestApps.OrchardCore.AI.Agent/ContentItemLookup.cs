using Microsoft.Extensions.DependencyInjection;
using OrchardCore.ContentManagement;
using OrchardCore.ContentManagement.Metadata;
using OrchardCore.Contents.Services;
using OrchardCore.Contents.ViewModels;
using OrchardCore.DisplayManagement.ModelBinding;

namespace CrestApps.OrchardCore.AI.Agent;

/// <summary>
/// Finds content items that are few and that people call by name: menus and taxonomies. It checks no permission on an item;
/// its caller decides which version of it a user may see.
/// </summary>
internal static class ContentItemLookup
{
    private const int MaxListed = 100;

    /// <summary>
    /// Lists the latest versions of the content items of one content type, by title. It runs the filter text a person
    /// types on the admin Content Items page through that page's parser and query service, so the caller gets what the
    /// page lists for them.
    /// </summary>
    /// <param name="services">The services of the tool invocation.</param>
    /// <param name="contentType">The technical name of the content type.</param>
    /// <returns>The content items, at most 100.</returns>
    public static async Task<List<ContentItem>> ListLatestAsync(IServiceProvider services, string contentType)
    {
        ArgumentNullException.ThrowIfNull(services);
        ArgumentException.ThrowIfNullOrEmpty(contentType);

        // The list of the admin Content Items page is part of the Contents feature.
        var filterParser = services.GetService<IContentsAdminListFilterParser>();

        // The 'type' filter lists every content type when it is given one that does not exist.
        if (filterParser is null ||
            services.GetService<IContentsAdminListQueryService>() is null ||
            await services.GetRequiredService<IContentDefinitionManager>().GetTypeDefinitionAsync(contentType) is null)
        {
            return [];
        }

        var options = new ContentOptionsViewModel
        {
            FilterResult = filterParser.Parse($"type:{contentType} status:{ContentsStatus.Latest} sort:{ContentsOrder.Title}"),
        };

        options.FilterResult.MapTo(options);

        // Only the first items are looked at, and nobody is told how many there are.
        var query = await CallerContentsListQuery.QueryAsync(services, options, CancellationToken.None, keepUnchecked: true);
        var contentItems = await query
            .Take(MaxListed)
            .ListAsync(services.GetRequiredService<IContentManager>());

        return (await CallerContentsListQuery.WithoutHiddenDraftsAsync(services, contentItems, CancellationToken.None))
            .Where(contentItem => string.Equals(contentItem.ContentType, contentType, StringComparison.OrdinalIgnoreCase))
            .ToList();
    }

    /// <summary>
    /// Finds the latest version of the content item that has an ID or an alias.
    /// </summary>
    /// <param name="services">The services of the tool invocation.</param>
    /// <param name="value">The content item ID or the alias.</param>
    /// <returns>The content item, or <see langword="null"/> when there is none.</returns>
    public static async Task<ContentItem> FindLatestAsync(IServiceProvider services, string value)
    {
        ArgumentNullException.ThrowIfNull(services);
        ArgumentException.ThrowIfNullOrEmpty(value);

        var contentManager = services.GetRequiredService<IContentManager>();
        var contentItem = await contentManager.GetAsync(value, VersionOptions.Latest);

        // The alias handles are there when the Alias feature is on.
        if (contentItem is not null || value.Contains(':') || services.GetService<IContentHandleManager>() is not { } handleManager)
        {
            return contentItem;
        }

        var contentItemId = await handleManager.GetContentItemIdAsync($"alias:{value}");

        return string.IsNullOrEmpty(contentItemId)
            ? null
            : await contentManager.GetAsync(contentItemId, VersionOptions.Latest);
    }
}
