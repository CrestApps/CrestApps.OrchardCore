using CrestApps.Core.Data.YesSql.Indexes;

namespace CrestApps.OrchardCore.Boards.Core.Indexes;

/// <summary>
/// Indexes boards by source, owner and team.
/// </summary>
public sealed class BoardIndex : CatalogItemIndex
{
    /// <summary>
    /// Gets or sets the name.
    /// </summary>
    public string Name { get; set; }

    /// <summary>
    /// Gets or sets the kind of the board's source.
    /// </summary>
    public string Source { get; set; }

    /// <summary>
    /// Gets or sets the user who keeps it, if it is personal.
    /// </summary>
    public string OwnerId { get; set; }

    /// <summary>
    /// Gets or sets the team it is shared with, if any.
    /// </summary>
    public string SharedWithTeamId { get; set; }

    /// <summary>
    /// Gets or sets where it is listed.
    /// </summary>
    public int Order { get; set; }

    /// <summary>
    /// Gets or sets when it last changed (or was created), in UTC.
    /// </summary>
    public DateTime ModifiedUtc { get; set; }
}
