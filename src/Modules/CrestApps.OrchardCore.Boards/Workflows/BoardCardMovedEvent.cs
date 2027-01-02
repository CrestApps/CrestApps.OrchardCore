using Microsoft.Extensions.Localization;

namespace CrestApps.OrchardCore.Boards.Workflows;

/// <summary>
/// Starts when a card is moved to another column of a board, after its source moved the record.
/// </summary>
public sealed class BoardCardMovedEvent : BoardEventActivity
{
    /// <summary>
    /// Initializes a new instance of the <see cref="BoardCardMovedEvent"/> class.
    /// </summary>
    /// <param name="stringLocalizer">The string localizer.</param>
    public BoardCardMovedEvent(IStringLocalizer<BoardCardMovedEvent> stringLocalizer)
        : base(stringLocalizer)
    {
    }

    /// <inheritdoc />
    public override string Name => BoardsConstants.WorkflowEvents.CardMoved;

    /// <inheritdoc />
    public override LocalizedString DisplayText => S["Board Card Moved"];
}
