namespace CrestApps.OrchardCore.Boards.Models;

/// <summary>
/// A card on a board: one record of the board's source as the viewer sees it. The source fills it; the board script
/// shows it without knowing what the record is.
/// </summary>
public sealed class BoardCard
{
    /// <summary>
    /// Gets the record's id in its source.
    /// </summary>
    public string Id { get; init; }

    /// <summary>
    /// Gets the record's number or short reference, such as <c>T-1042</c>.
    /// </summary>
    public string Number { get; init; }

    /// <summary>
    /// Gets the record's title.
    /// </summary>
    public string Title { get; init; }

    /// <summary>
    /// Gets the address of the record's page.
    /// </summary>
    public string Url { get; init; }

    /// <summary>
    /// Gets the record's status now.
    /// </summary>
    public string StatusId { get; init; }

    /// <summary>
    /// Gets the name of the record's status.
    /// </summary>
    public string StatusName { get; init; }

    /// <summary>
    /// Gets the color of the record's status, if any.
    /// </summary>
    public string StatusColor { get; init; }

    /// <summary>
    /// Gets the group of the record's status (<see cref="BoardStatus.Group"/>).
    /// </summary>
    public string Group { get; init; }

    /// <summary>
    /// Gets whether the viewer may move the card.
    /// </summary>
    public bool CanMove { get; init; }

    /// <summary>
    /// Gets when the record last changed, in UTC; the script shows it relative to now.
    /// </summary>
    public DateTime? UpdatedUtc { get; init; }

    /// <summary>
    /// Gets when the record last changed, in the viewer's time zone, for the tooltip.
    /// </summary>
    public string UpdatedText { get; init; }

    /// <summary>
    /// Gets the badges under the title, such as the priority or the due date.
    /// </summary>
    public IReadOnlyList<BoardCardTag> Tags { get; init; } = [];

    /// <summary>
    /// Gets the people and places at the bottom of the card, such as the requester, the assignee and the team.
    /// </summary>
    public IReadOnlyList<BoardCardTag> Meta { get; init; } = [];

    /// <summary>
    /// Gets the swimlane the card belongs to for the board's swimlane field, or <see langword="null"/> when the board
    /// has none.
    /// </summary>
    public BoardLane Lane { get; init; }
}
