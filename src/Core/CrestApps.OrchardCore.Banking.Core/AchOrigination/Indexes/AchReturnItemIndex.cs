using CrestApps.Core.Data.YesSql.Indexes;

namespace CrestApps.OrchardCore.Banking.AchOrigination.Core.Indexes;

/// <summary>
/// Finds returns and notices of change by what they are about, their status and their code.
/// </summary>
public sealed class AchReturnItemIndex : CatalogItemIndex
{
    /// <summary>
    /// Gets or sets what the bank sent back.
    /// </summary>
    public string Kind { get; set; }

    /// <summary>
    /// Gets or sets the status.
    /// </summary>
    public string Status { get; set; }

    /// <summary>
    /// Gets or sets the trace number of the entry it is about.
    /// </summary>
    public string TraceNumber { get; set; }

    /// <summary>
    /// Gets or sets the return or change code.
    /// </summary>
    public string Code { get; set; }

    /// <summary>
    /// Gets or sets the name on the entry.
    /// </summary>
    public string Name { get; set; }

    /// <summary>
    /// Gets or sets the id of the file the entry was sent in.
    /// </summary>
    public string FileId { get; set; }

    /// <summary>
    /// Gets or sets the kind of source whose access rules apply.
    /// </summary>
    public string SourceKind { get; set; }

    /// <summary>
    /// Gets or sets the source kind and access scope, so lists read only the returns a person may see.
    /// </summary>
    public string AccessKey { get; set; }

    /// <summary>
    /// Gets or sets when it was imported.
    /// </summary>
    public DateTime ReceivedUtc { get; set; }
}
