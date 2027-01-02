using CrestApps.Core.Data.YesSql.Indexes;

namespace CrestApps.OrchardCore.Projects.Core.Indexes;

/// <summary>
/// Maps a change order to its project, number and status.
/// </summary>
public sealed class ChangeOrderIndex : CatalogItemIndex
{
    /// <summary>Gets or sets the project.</summary>
    public string ProjectId { get; set; }

    /// <summary>Gets or sets the number.</summary>
    public string Number { get; set; }

    /// <summary>Gets or sets the status.</summary>
    public string Status { get; set; }

    /// <summary>Gets or sets when it was created, in UTC.</summary>
    public DateTime CreatedUtc { get; set; }
}
