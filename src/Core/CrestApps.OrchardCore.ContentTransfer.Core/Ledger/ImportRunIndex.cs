using CrestApps.Core.Data.YesSql.Indexes;

namespace CrestApps.OrchardCore.ContentTransfer.Ledger;

/// <summary>
/// Finds the runs of an importer.
/// </summary>
public sealed class ImportRunIndex : CatalogItemIndex
{
    /// <summary>
    /// Gets or sets the id of the run's document, which tells two runs of the same moment apart: the later one is higher.
    /// </summary>
    public long DocumentId { get; set; }

    /// <summary>
    /// Gets or sets the importer.
    /// </summary>
    public string Importer { get; set; }

    /// <summary>
    /// Gets or sets where the run stands.
    /// </summary>
    public ImportRunStatus Status { get; set; }

    /// <summary>
    /// Gets or sets when it was asked for.
    /// </summary>
    public DateTime CreatedUtc { get; set; }
}
