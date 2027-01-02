using System.Text.Json.Nodes;
using CrestApps.OrchardCore.AI.Agent.Contents;
using CrestApps.OrchardCore.AI.Agent.Flows;
using Microsoft.Extensions.DependencyInjection;
using OrchardCore.ContentManagement;

namespace CrestApps.OrchardCore.AI.Agent.Menus;

/// <summary>
/// Finds what publishing a menu does besides the change at hand. The items of a menu are saved and published together, so
/// publishing one new link takes every pending change live, links to pages nobody can open yet included.
/// </summary>
internal static class MenuPublishCheck
{
    // The most changes and links named, so a menu that is new in whole doesn't fill the model's context.
    private const int MaxNamed = 12;

    /// <summary>
    /// Describes the changes of a menu that wait to be published: what its latest version has that the live one has not.
    /// </summary>
    /// <param name="services">The services of the tool invocation.</param>
    /// <param name="menu">The latest version of the menu.</param>
    /// <returns>The changes, empty when none wait.</returns>
    public static async Task<IReadOnlyList<string>> GetPendingChangesAsync(IServiceProvider services, ContentItem menu)
    {
        ArgumentNullException.ThrowIfNull(services);
        ArgumentNullException.ThrowIfNull(menu);

        if (menu.Published)
        {
            return [];
        }

        var live = await GetItemsAsync(services, menu.ContentItemId);
        var pending = GetItems(NestedContentItemTree.ToJson(services, menu));
        var changes = new List<string>();

        foreach (var (id, item) in pending)
        {
            if (!live.TryGetValue(id, out var liveItem))
            {
                changes.Add($"added '{item.Title}'");
            }
            else if (item.Content != liveItem.Content || item.Parent != liveItem.Parent)
            {
                changes.Add($"changed '{item.Title}'");
            }
        }

        changes.AddRange(live.Where(item => !pending.ContainsKey(item.Key)).Select(item => $"removed '{item.Value.Title}'"));

        if (changes.Count == 0 && !pending.Keys.SequenceEqual(live.Keys, StringComparer.Ordinal))
        {
            changes.Add("another order of the items");
        }

        return Limit(changes);
    }

    /// <summary>
    /// Finds the links of a menu that lead to a page that isn't published, leaving out those the live menu has already.
    /// </summary>
    /// <param name="services">The services of the tool invocation.</param>
    /// <param name="menuContentItemId">The ID of the menu.</param>
    /// <param name="root">The JSON of the menu, as it would be published.</param>
    /// <param name="cancellationToken">The cancellation token.</param>
    /// <returns>The links, each with its title and where it leads.</returns>
    public static async Task<IReadOnlyList<string>> GetUnpublishedLinksAsync(IServiceProvider services, string menuContentItemId, JsonObject root, CancellationToken cancellationToken)
    {
        ArgumentNullException.ThrowIfNull(services);
        ArgumentNullException.ThrowIfNull(root);

        var live = (await GetItemsAsync(services, menuContentItemId)).Values.Select(item => item.Target).ToHashSet(StringComparer.OrdinalIgnoreCase);
        var links = new List<string>();

        foreach (var item in GetItems(root).Values.Where(item => item.Target is not null && !live.Contains(item.Target)))
        {
            if (item.LinkedContentItemId is { } linkedId)
            {
                var contentManager = services.GetRequiredService<IContentManager>();

                if (await contentManager.GetAsync(linkedId, VersionOptions.Published) is null)
                {
                    links.Add($"'{item.Title}' (content item {linkedId})");
                }

                continue;
            }

            var routes = await ContentItemRoutes.FindAsync(services, item.Path, cancellationToken);

            if (routes.Count > 0 && !routes.Any(route => route.Published))
            {
                links.Add($"'{item.Title}' ({item.Path})");
            }
        }

        return Limit(links);
    }

    private static List<string> Limit(List<string> values)
        => values.Count > MaxNamed ? [.. values.Take(MaxNamed), $"and {values.Count - MaxNamed} more"] : values;

    private static async Task<Dictionary<string, MenuLink>> GetItemsAsync(IServiceProvider services, string menuContentItemId)
        => await services.GetRequiredService<IContentManager>().GetAsync(menuContentItemId, VersionOptions.Published) is { } published
            ? GetItems(NestedContentItemTree.ToJson(services, published))
            : [];

    private static Dictionary<string, MenuLink> GetItems(JsonObject root)
    {
        var items = new Dictionary<string, MenuLink>(StringComparer.Ordinal);

        foreach (var entry in ContentItemListTree.Menu.GetEntries(root))
        {
            if (NestedContentItemTree.GetString(entry.Item, nameof(ContentItem.ContentItemId)) is { Length: > 0 } id)
            {
                items.TryAdd(id, MenuContent.ReadLink(entry));
            }
        }

        return items;
    }
}
