using OrchardCore.ContentManagement;

namespace CrestApps.OrchardCore.ThemeDesigner.StarterDesigns;

/// <summary>
/// What a template shows of a content item, whatever its type is called and its fields are named: the
/// <c>content_card</c> filter gives it. What an item doesn't have is <see langword="null"/>.
/// </summary>
public sealed class ContentCard
{
    /// <summary>
    /// Gets the item.
    /// </summary>
    public ContentItem Item { get; init; }

    /// <summary>
    /// Gets its title.
    /// </summary>
    public string Title { get; init; }

    /// <summary>
    /// Gets whether it is the home page, or becomes it once it is published.
    /// </summary>
    public bool IsHome { get; init; }

    /// <summary>
    /// Gets whether the page is one a designer previews, which shows drafts.
    /// </summary>
    public bool IsPreview { get; init; }

    /// <summary>
    /// Gets whether it has a page of its own to link to.
    /// </summary>
    public bool HasPage { get; init; }

    /// <summary>
    /// Gets the sentence that introduces it, such as a subtitle.
    /// </summary>
    public string Lead { get; init; }

    /// <summary>
    /// Gets a short plain text about it: the lead, its description or the start of its body. It is longer when the item has
    /// no page to read the rest on.
    /// </summary>
    public string Summary { get; init; }

    /// <summary>
    /// Gets its price.
    /// </summary>
    public string Price { get; init; }

    /// <summary>
    /// Gets whether the price is a number only, so it needs the sign of a currency.
    /// </summary>
    public bool IsPriceNumber { get; init; }

    /// <summary>
    /// Gets when it takes place, as an ISO 8601 date with the time when it has one.
    /// </summary>
    public string When { get; init; }

    /// <summary>
    /// Gets the date written out, such as Friday, January 15, 2027.
    /// </summary>
    public string DateText { get; init; }

    /// <summary>
    /// Gets the time of day, such as 7:30 PM.
    /// </summary>
    public string TimeText { get; init; }

    /// <summary>
    /// Gets the day of the month.
    /// </summary>
    public string Day { get; init; }

    /// <summary>
    /// Gets the short name of the month.
    /// </summary>
    public string Month { get; init; }

    /// <summary>
    /// Gets where it takes place.
    /// </summary>
    public string Place { get; init; }

    /// <summary>
    /// Gets the path of its picture in the media library.
    /// </summary>
    public string Image { get; init; }

    /// <summary>
    /// Gets the picture its page shows on top, when the field holds only that one. A field with more shows them itself.
    /// </summary>
    public string PageImage { get; init; }

    /// <summary>
    /// Gets the text for who can't see the picture.
    /// </summary>
    public string ImageText { get; init; }

    /// <summary>
    /// Gets the address of the link it has, such as one to a ticket shop.
    /// </summary>
    public string LinkUrl { get; init; }

    /// <summary>
    /// Gets the text of the link.
    /// </summary>
    public string LinkText { get; init; }

    /// <summary>
    /// Gets when it was published, for an article: written out as a date.
    /// </summary>
    public string PublishedText { get; init; }

    /// <summary>
    /// Gets its other short values, such as a duration.
    /// </summary>
    public IReadOnlyList<ContentCardDetail> Details { get; init; } = [];

    /// <summary>
    /// Gets the list the item is in, when that has a page.
    /// </summary>
    public ContentItem List { get; init; }

    /// <summary>
    /// Gets the names of the parts of the page that show the price, date, place, picture, lead and link, for
    /// <c>shape_remove_item</c>, so a template that shows them itself doesn't show them twice.
    /// </summary>
    public IReadOnlyList<string> Shapes { get; init; } = [];
}
