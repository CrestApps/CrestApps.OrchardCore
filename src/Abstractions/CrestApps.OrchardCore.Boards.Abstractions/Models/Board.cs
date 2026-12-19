using System.Text.Json.Nodes;
using System.Text.Json.Serialization;
using CrestApps.Core.Models;

namespace CrestApps.OrchardCore.Boards.Models;

/// <summary>
/// A board: cards in columns, each column holding one or more status values of the board's source (the statuses of
/// tickets, the stages of opportunities). Dragging a card to another column asks the source to move its record to one
/// of the column's statuses. A board shows only the cards its viewer may see in the source.
/// </summary>
public sealed class Board : CatalogItem
{
    /// <summary>
    /// The most columns a board has.
    /// </summary>
    public const int MaxColumns = 20;

    /// <summary>
    /// Gets or sets the board's name.
    /// </summary>
    public string Name { get; set; }

    /// <summary>
    /// Gets or sets what the board is for.
    /// </summary>
    public string Description { get; set; }

    /// <summary>
    /// Gets or sets the kind of the board source its cards come from, such as <c>Ticket</c>.
    /// </summary>
    public string Source { get; set; }

    /// <summary>
    /// Gets or sets the columns, from left to right.
    /// </summary>
    public List<BoardColumn> Columns { get; set; } = [];

    /// <summary>
    /// Gets or sets which records the board shows, in the shape its source reads (for tickets: desks, teams, types,
    /// assignee and the order of the cards). The columns decide the statuses.
    /// </summary>
    public JsonObject Filter { get; set; }

    /// <summary>
    /// Gets or sets the field the cards are grouped by in rows (swimlanes), one of the source's swimlane fields; empty
    /// shows one row.
    /// </summary>
    public string SwimlaneField { get; set; }

    /// <summary>
    /// Gets or sets the user who keeps it; empty for a board everybody (or a team) shares.
    /// </summary>
    public string OwnerId { get; set; }

    /// <summary>
    /// Gets or sets the team it is shared with; empty shares it with everybody (or nobody, when it has an owner).
    /// </summary>
    public string SharedWithTeamId { get; set; }

    /// <summary>
    /// Gets or sets where it is listed; lower comes first.
    /// </summary>
    public int Order { get; set; }

    /// <summary>
    /// Gets or sets when it was created, in UTC.
    /// </summary>
    public DateTime CreatedUtc { get; set; }

    /// <summary>
    /// Gets or sets when it last changed, in UTC.
    /// </summary>
    public DateTime? ModifiedUtc { get; set; }

    /// <summary>
    /// Gets who the board is for, from <see cref="OwnerId"/> and <see cref="SharedWithTeamId"/>.
    /// </summary>
    [JsonIgnore]
    public BoardSharing Sharing
        => !string.IsNullOrEmpty(OwnerId)
            ? BoardSharing.Personal
            : string.IsNullOrEmpty(SharedWithTeamId) ? BoardSharing.Everybody : BoardSharing.Team;
}
