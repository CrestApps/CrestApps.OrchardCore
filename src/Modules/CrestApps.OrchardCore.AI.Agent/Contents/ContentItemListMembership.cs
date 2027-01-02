using System.Text.Json.Nodes;
using Microsoft.Extensions.DependencyInjection;
using OrchardCore.ContentManagement;
using OrchardCore.ContentManagement.Metadata;
using OrchardCore.Lists.Indexes;
using OrchardCore.Lists.Models;
using YesSql;
using YSession = YesSql.ISession;

namespace CrestApps.OrchardCore.AI.Agent.Contents;

/// <summary>
/// Puts a content item in the list of another one, as creating it from that item's page in the admin does. The page of the
/// list shows its published items.
/// </summary>
internal static class ContentItemListMembership
{
    /// <summary>
    /// Writes the part that places a content item in a list into the JSON of the content item.
    /// </summary>
    /// <param name="services">The services of the tool invocation.</param>
    /// <param name="payload">The JSON of the content item, which gets the part.</param>
    /// <param name="contentType">The content type of the content item.</param>
    /// <param name="existing">The stored content item, or <see langword="null"/> for a new one.</param>
    /// <param name="listContentItemId">The ID of the content item that has the list.</param>
    /// <param name="cancellationToken">The cancellation token.</param>
    /// <returns>Why it can't be put there, or <see langword="null"/>.</returns>
    public static async Task<string> SetAsync(IServiceProvider services, JsonObject payload, string contentType, ContentItem existing, string listContentItemId, CancellationToken cancellationToken)
    {
        ArgumentNullException.ThrowIfNull(services);
        ArgumentNullException.ThrowIfNull(payload);

        listContentItemId = listContentItemId.Trim();

        var list = await services.GetRequiredService<IContentManager>().GetAsync(listContentItemId, VersionOptions.Latest);

        if (list is null)
        {
            return $"there is no content item with the ID '{listContentItemId}' to put the item in.";
        }

        if (existing is not null && string.Equals(existing.ContentItemId, list.ContentItemId, StringComparison.OrdinalIgnoreCase))
        {
            return "an item cannot be put in its own list.";
        }

        var definition = await services.GetRequiredService<IContentDefinitionManager>().GetTypeDefinitionAsync(list.ContentType);
        var listPart = definition?.Parts.FirstOrDefault(part => part.PartDefinition.Name == nameof(ListPart));

        if (listPart is null)
        {
            return $"'{list.DisplayText}' is a '{list.ContentType}', which has no List part. Give the ID of an item that has a list. When there is none, make a type of its own for it, such as {contentType}List, with TitlePart, AutoroutePart and ListPart and the settings {{\"ListPartSettings\": {{\"ContainedContentTypes\": [\"{contentType}\"]}}}}, and create one item of it. A List part on '{list.ContentType}' would put a list on every item of that type.";
        }

        var settings = listPart.GetSettings<ListPartSettings>();

        if (settings.ContainedContentTypes?.Contains(contentType, StringComparer.OrdinalIgnoreCase) != true)
        {
            return $"the list of '{list.ContentType}' does not take '{contentType}' items. Add it to ListPartSettings.ContainedContentTypes with saveContentTypePart first. It takes: {string.Join(", ", settings.ContainedContentTypes ?? [])}.";
        }

        // An item that is in this list already keeps its place.
        var order = existing?.TryGet<ContainedPart>(out var contained) == true && contained.ListContentItemId == list.ContentItemId
            ? contained.Order
            : settings.EnableOrdering ? await GetNextOrderAsync(services, list.ContentItemId, cancellationToken) : 0;

        payload[nameof(ContainedPart)] = new JsonObject
        {
            [nameof(ContainedPart.ListContentItemId)] = list.ContentItemId,
            [nameof(ContainedPart.ListContentType)] = list.ContentType,
            [nameof(ContainedPart.Order)] = order,
        };

        return null;
    }

    private static async Task<int> GetNextOrderAsync(IServiceProvider services, string listContentItemId, CancellationToken cancellationToken)
    {
        var last = await services.GetRequiredService<YSession>()
            .QueryIndex<ContainedPartIndex>(index => index.ListContentItemId == listContentItemId)
            .OrderByDescending(index => index.Order)
            .FirstOrDefaultAsync(cancellationToken);

        return last is null ? 0 : last.Order + 1;
    }
}
