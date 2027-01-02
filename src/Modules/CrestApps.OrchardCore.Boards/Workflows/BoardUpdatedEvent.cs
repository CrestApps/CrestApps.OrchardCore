using Microsoft.Extensions.Localization;

namespace CrestApps.OrchardCore.Boards.Workflows;

/// <summary>
/// Starts when a board is changed.
/// </summary>
public sealed class BoardUpdatedEvent : BoardEventActivity
{
    /// <summary>
    /// Initializes a new instance of the <see cref="BoardUpdatedEvent"/> class.
    /// </summary>
    /// <param name="stringLocalizer">The string localizer.</param>
    public BoardUpdatedEvent(IStringLocalizer<BoardUpdatedEvent> stringLocalizer)
        : base(stringLocalizer)
    {
    }

    /// <inheritdoc />
    public override string Name => BoardsConstants.WorkflowEvents.BoardUpdated;

    /// <inheritdoc />
    public override LocalizedString DisplayText => S["Board Updated"];
}
