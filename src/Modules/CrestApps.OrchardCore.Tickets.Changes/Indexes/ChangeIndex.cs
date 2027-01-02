using CrestApps.OrchardCore.Tickets.Models;
using YesSql.Indexes;

namespace CrestApps.OrchardCore.Tickets.Changes.Indexes;

/// <summary>
/// One row per change, the latest version of a ticket with a <see cref="ChangePart"/>: the change list, the standard
/// change templates, the change calendar and the overlap check read it. Kept beside the ticket index, which stays as
/// Tickets defines it.
/// </summary>
public sealed class ChangeIndex : MapIndex
{
    /// <summary>
    /// Gets or sets the ticket's content item id.
    /// </summary>
    public string ContentItemId { get; set; }

    /// <summary>
    /// Gets or sets the ticket's desk.
    /// </summary>
    public string DeskId { get; set; }

    /// <summary>
    /// Gets or sets the ticket number.
    /// </summary>
    public string Number { get; set; }

    /// <summary>
    /// Gets or sets the change's type.
    /// </summary>
    public string ChangeType { get; set; }

    /// <summary>
    /// Gets or sets the change's state.
    /// </summary>
    public string State { get; set; }

    /// <summary>
    /// Gets or sets the change's risk.
    /// </summary>
    public string Risk { get; set; }

    /// <summary>
    /// Gets or sets when it is planned to start, in UTC.
    /// </summary>
    public DateTime? PlannedStartUtc { get; set; }

    /// <summary>
    /// Gets or sets when it is planned to end, in UTC.
    /// </summary>
    public DateTime? PlannedEndUtc { get; set; }

    /// <summary>
    /// Gets or sets whether it is a standard change template.
    /// </summary>
    public bool IsTemplate { get; set; }
}
