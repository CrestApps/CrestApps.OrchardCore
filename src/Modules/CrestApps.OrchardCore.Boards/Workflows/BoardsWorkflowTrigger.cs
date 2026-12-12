using CrestApps.Core.Handlers;
using CrestApps.Core.Models;
using CrestApps.OrchardCore.Boards.Models;
using CrestApps.OrchardCore.Boards.Services;
using Microsoft.Extensions.DependencyInjection;
using OrchardCore.Environment.Shell.Scope;
using OrchardCore.Workflows.Services;

namespace CrestApps.OrchardCore.Boards.Workflows;

/// <summary>
/// Starts the Boards workflow events after the change is saved: a board created, changed or deleted, and a card moved.
/// The correlation id is the board's id.
/// </summary>
internal sealed class BoardsWorkflowTrigger : CatalogEntryHandlerBase<Board>, IBoardObserver
{
    /// <inheritdoc/>
    public override Task CreatedAsync(CreatedContext<Board> context, CancellationToken cancellationToken = default)
        => TriggerAsync(BoardsConstants.WorkflowEvents.BoardCreated, BoardInput(context.Model), context.Model.ItemId);

    /// <inheritdoc/>
    public override Task UpdatedAsync(UpdatedContext<Board> context, CancellationToken cancellationToken = default)
        => TriggerAsync(BoardsConstants.WorkflowEvents.BoardUpdated, BoardInput(context.Model), context.Model.ItemId);

    /// <inheritdoc/>
    public override Task DeletedAsync(DeletedContext<Board> context, CancellationToken cancellationToken = default)
        => TriggerAsync(BoardsConstants.WorkflowEvents.BoardDeleted, BoardInput(context.Model), context.Model.ItemId);

    /// <inheritdoc/>
    public Task CardMovedAsync(BoardCardMoved change, CancellationToken cancellationToken = default)
    {
        var input = BoardInput(change.Board);

        input["CardId"] = change.CardId;
        input["CardNumber"] = change.Card?.Number;
        input["CardTitle"] = change.Card?.Title;
        input["ColumnId"] = change.Column?.Id;
        input["ColumnName"] = change.Column?.Name;
        input["PreviousStatusId"] = change.PreviousStatusId;
        input["StatusId"] = change.StatusId;
        input["UserName"] = change.User?.Identity?.Name;

        return TriggerAsync(BoardsConstants.WorkflowEvents.CardMoved, input, change.Board.ItemId);
    }

    internal static Dictionary<string, object> BoardInput(Board board)
        => new()
        {
            ["BoardId"] = board.ItemId,
            ["BoardName"] = board.Name,
            ["Source"] = board.Source,
            ["OwnerId"] = board.OwnerId,
            ["SharedWithTeamId"] = board.SharedWithTeamId,
        };

    private static Task TriggerAsync(string name, Dictionary<string, object> input, string correlationId)
    {
        ShellScope.AddDeferredTask(scope => scope.ServiceProvider.GetRequiredService<IWorkflowManager>().TriggerEventAsync(name, input, correlationId));

        return Task.CompletedTask;
    }
}
