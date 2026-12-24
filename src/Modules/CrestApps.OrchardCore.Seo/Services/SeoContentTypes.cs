using OrchardCore.ContentManagement.Metadata;
using OrchardCore.ContentManagement.Metadata.Models;

namespace CrestApps.OrchardCore.Seo.Services;

/// <summary>
/// Finds the content types whose items have public pages of their own, which are the ones llms.txt lists and the
/// audit scores.
/// </summary>
internal static class SeoContentTypes
{
    /// <summary>
    /// Lists the content types whose items have pages of their own: those with an Autoroute part. An Alias part alone
    /// gives an item a name to find it by, such as a menu's, not a page.
    /// </summary>
    /// <param name="contentDefinitionManager">The content definition manager.</param>
    /// <returns>The content type definitions.</returns>
    public static async Task<IEnumerable<ContentTypeDefinition>> ListPageTypesAsync(this IContentDefinitionManager contentDefinitionManager)
        => (await contentDefinitionManager.ListTypeDefinitionsAsync())
            .Where(type => type.Parts.Any(part => part.PartDefinition.Name == "AutoroutePart"));
}
