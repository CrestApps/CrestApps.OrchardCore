using OrchardCore.ContentManagement;

namespace CrestApps.OrchardCore.ThemeDesigner.StarterDesigns;

/// <summary>
/// Items of a content type for a section of a page: the <c>content_cards</c> filter gives it.
/// </summary>
public sealed class ContentCardGroup
{
    /// <summary>
    /// Gets the items.
    /// </summary>
    public IReadOnlyList<ContentCard> Cards { get; init; } = [];

    /// <summary>
    /// Gets the list all of them are in, when that has a page.
    /// </summary>
    public ContentItem List { get; init; }
}
