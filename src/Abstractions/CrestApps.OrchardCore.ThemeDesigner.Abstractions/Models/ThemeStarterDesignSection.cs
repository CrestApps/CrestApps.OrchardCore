namespace CrestApps.OrchardCore.ThemeDesigner.Models;

/// <summary>
/// A section of the home page that shows items of a content type.
/// </summary>
public sealed class ThemeStarterDesignSection
{
    /// <summary>
    /// How many items a section shows when nobody says.
    /// </summary>
    public const int DefaultCount = 6;

    /// <summary>
    /// The most items a section shows.
    /// </summary>
    public const int MaxCount = 12;

    /// <summary>
    /// Gets or sets the content type.
    /// </summary>
    public string ContentType { get; set; }

    /// <summary>
    /// Gets or sets the heading, or nothing for the title of the list the items are in.
    /// </summary>
    public string Heading { get; set; }

    /// <summary>
    /// Gets or sets a sentence under the heading.
    /// </summary>
    public string Text { get; set; }

    /// <summary>
    /// Gets or sets which items it shows, or <see langword="null"/> to choose by what the items have.
    /// </summary>
    public ThemeStarterDesignSectionOrder? Show { get; set; }

    /// <summary>
    /// Gets or sets how many items it shows.
    /// </summary>
    public int Count { get; set; } = DefaultCount;
}
