using System.Text.Json.Nodes;
using Microsoft.Extensions.DependencyInjection;
using OrchardCore.ContentManagement;
using OrchardCore.ContentManagement.Records;
using YesSql;

namespace CrestApps.OrchardCore.ReferenceCompany.Layers;

/// <summary>
/// What the layers share to read a company's state.
/// </summary>
internal static class StateReading
{
    /// <summary>
    /// Reads the published content items of a type.
    /// </summary>
    public static Task<IReadOnlyList<ContentItem>> ReadContentAsync(this IServiceProvider services, string contentType)
        => services.GetRequiredService<ISession>().Query<ContentItem, ContentItemIndex>(index => index.ContentType == contentType && index.Published).ListAsync();

    /// <summary>
    /// Reads the latest version of the content items of a type, drafts included.
    /// </summary>
    public static Task<IReadOnlyList<ContentItem>> ReadLatestContentAsync(this IServiceProvider services, string contentType)
        => services.GetRequiredService<ISession>().Query<ContentItem, ContentItemIndex>(index => index.ContentType == contentType && index.Latest).ListAsync();

    /// <summary>
    /// Reads all documents of a type in a collection.
    /// </summary>
    public static Task<IReadOnlyList<T>> ReadDocumentsAsync<T>(this IServiceProvider services, string collection = null)
        where T : class
        => services.GetRequiredService<ISession>().Query<T>(collection: collection).ListAsync();

    /// <summary>
    /// Returns a part or a field of a content item, by its path, as JSON.
    /// </summary>
    public static JsonNode Json(this ContentItem contentItem, params string[] path)
    {
        JsonNode node = (JsonObject)contentItem.Content;

        foreach (var name in path)
        {
            node = (node as JsonObject)?[name];
        }

        return node;
    }
}
