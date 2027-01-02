using CrestApps.Core.Services;
using CrestApps.OrchardCore.Boards.Models;
using CrestApps.OrchardCore.Boards.Services;
using CrestApps.OrchardCore.Tickets.Models;
using CrestApps.OrchardCore.YesSql.Core.Upgrades;

namespace CrestApps.OrchardCore.Tickets.Boards;

/// <summary>
/// Shows the earlier ticket boards that have not been moved to Boards yet, while <see cref="TicketBoardsToBoardsStep"/>
/// is pending, so nobody loses a board during the move. A board moved is read from Boards, which wins by id.
/// </summary>
public sealed class TicketBoardsFallbackProvider : IBoardFallbackProvider
{
    private readonly ICatalog<TicketBoard> _ticketBoards;
    private readonly ResumableSteps _steps;
    private IReadOnlyList<Board> _boards;

    /// <summary>
    /// Initializes a new instance of the <see cref="TicketBoardsFallbackProvider"/> class.
    /// </summary>
    /// <param name="ticketBoards">The earlier ticket boards.</param>
    /// <param name="steps">The resumable steps.</param>
    public TicketBoardsFallbackProvider(ICatalog<TicketBoard> ticketBoards, ResumableSteps steps)
    {
        _ticketBoards = ticketBoards;
        _steps = steps;
    }

    /// <inheritdoc/>
    public async Task<IReadOnlyList<Board>> GetBoardsAsync(CancellationToken cancellationToken = default)
        => _boards ??= await _steps.IsPendingAsync(TicketBoardsToBoardsStep.StepName)
            ? [.. (await _ticketBoards.GetAllAsync(cancellationToken)).Select(TicketBoardMapping.ToBoard)]
            : [];
}
