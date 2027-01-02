using CrestApps.OrchardCore.Records;

namespace CrestApps.OrchardCore.Resources.ViewComponents;

/// <summary>
/// One link as the record sees it.
/// </summary>
public class RecordLinkItemViewModel
{
    /// <summary>
    /// Gets or sets the linked record.
    /// </summary>
    public RecordRef Record { get; set; }

    /// <summary>
    /// Gets or sets the kind read from the record the list is about.
    /// </summary>
    public string Kind { get; set; }

    /// <summary>
    /// Gets or sets the kind as people see it.
    /// </summary>
    public string KindDisplayName { get; set; }

    /// <summary>
    /// Gets or sets the linked record's kind as people see it, such as "Ticket".
    /// </summary>
    public string RecordKindDisplayName { get; set; }

    /// <summary>
    /// Gets or sets the linked record's title.
    /// </summary>
    public string Title { get; set; }

    /// <summary>
    /// Gets or sets the linked record's second line, or <see langword="null"/>.
    /// </summary>
    public string Description { get; set; }

    /// <summary>
    /// Gets or sets the linked record's admin page, or <see langword="null"/>.
    /// </summary>
    public string Url { get; set; }

    /// <summary>
    /// Gets or sets when the link was made (UTC).
    /// </summary>
    public DateTime CreatedUtc { get; set; }
}
