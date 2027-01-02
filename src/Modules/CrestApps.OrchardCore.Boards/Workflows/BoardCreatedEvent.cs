using Microsoft.Extensions.Localization;

namespace CrestApps.OrchardCore.Boards.Workflows;

/// <summary>
/// Starts when a board is created.
/// </summary>
public sealed class BoardCreatedEvent : BoardEventActivity
{
    /// <summary>
    /// Initializes a new instance of the <see cref="BoardCreatedEvent"/> class.
    /// </summary>
    /// <param name="stringLocalizer">The string localizer.</param>
    public BoardCreatedEvent(IStringLocalizer<BoardCreatedEvent> stringLocalizer)
        : base(stringLocalizer)
    {
    }

    /// <inheritdoc />
    public override string Name => BoardsConstants.WorkflowEvents.BoardCreated;

    /// <inheritdoc />
    public override LocalizedString DisplayText => S["Board Created"];
}
