using CrestApps.Core.Data.YesSql.Indexes;

namespace CrestApps.OrchardCore.YesSql.Core.Records;

/// <summary>
/// One row per record link, so a record finds the links made on it and the links made to it.
/// </summary>
public sealed class RecordLinkIndex : CatalogItemIndex
{
    /// <summary>
    /// Gets or sets the record kind of the record the link was made on.
    /// </summary>
    public string FromKind { get; set; }

    /// <summary>
    /// Gets or sets the id of the record the link was made on.
    /// </summary>
    public string FromId { get; set; }

    /// <summary>
    /// Gets or sets the record kind of the record it links to.
    /// </summary>
    public string ToKind { get; set; }

    /// <summary>
    /// Gets or sets the id of the record it links to.
    /// </summary>
    public string ToId { get; set; }

    /// <summary>
    /// Gets or sets the link kind.
    /// </summary>
    public string Kind { get; set; }

    /// <summary>
    /// Gets or sets when the link was made.
    /// </summary>
    public DateTime CreatedUtc { get; set; }
}
