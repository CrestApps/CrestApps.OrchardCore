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

/// <summary>
/// A badge on a card.
/// </summary>
/// <param name="Text">What the badge says.</param>
/// <param name="Icon">The classes of its Font Awesome icon, if any.</param>
/// <param name="Title">What it is, shown on hover.</param>
/// <param name="Color">The color of its icon, if any.</param>
/// <param name="Variant">A Bootstrap color the whole badge takes, such as <c>danger</c>; empty for a plain badge.</param>
public sealed record BoardCardTag(string Text, string Icon = null, string Title = null, string Color = null, string Variant = null);

/// <summary>
/// A swimlane: the row of a board that holds the cards with one value of the swimlane field.
/// </summary>
/// <param name="Key">The value, such as a user id; empty for the cards with none.</param>
/// <param name="Name">The row's name.</param>
public sealed record BoardLane(string Key, string Name);

/// <summary>
/// A field a board source can group cards by in swimlanes.
/// </summary>
/// <param name="Name">The field's technical name, kept on the board.</param>
/// <param name="DisplayName">The field's name as people see it.</param>
public sealed record BoardSwimlaneField(string Name, string DisplayName);
