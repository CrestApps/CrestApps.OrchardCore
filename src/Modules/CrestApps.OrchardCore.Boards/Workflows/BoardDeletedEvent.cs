using Microsoft.Extensions.Localization;

namespace CrestApps.OrchardCore.Boards.Workflows;

/// <summary>
/// Starts when a board is deleted.
/// </summary>
public sealed class BoardDeletedEvent : BoardEventActivity
{
    /// <summary>
    /// Initializes a new instance of the <see cref="BoardDeletedEvent"/> class.
    /// </summary>
    /// <param name="stringLocalizer">The string localizer.</param>
    public BoardDeletedEvent(IStringLocalizer<BoardDeletedEvent> stringLocalizer)
        : base(stringLocalizer)
    {
    }

    /// <inheritdoc />
    public override string Name => BoardsConstants.WorkflowEvents.BoardDeleted;

    /// <inheritdoc />
    public override LocalizedString DisplayText => S["Board Deleted"];
}
