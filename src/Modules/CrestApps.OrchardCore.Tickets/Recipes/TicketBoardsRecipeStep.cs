using System.Text.Json.Nodes;
using CrestApps.OrchardCore.Boards;
using CrestApps.OrchardCore.Boards.Models;
using CrestApps.OrchardCore.Core.Recipes;
using CrestApps.OrchardCore.Tickets.Boards;
using Microsoft.Extensions.DependencyInjection;
using OrchardCore.Recipes.Models;
using OrchardCore.Recipes.Services;

namespace CrestApps.OrchardCore.Tickets.Recipes;

/// <summary>
/// Creates or updates ticket boards, matched by id, as boards of the Boards building block whose source is tickets. A
/// board's <c>Query</c> (which tickets it shows) becomes the board's filter; a personal board names its owner by user
/// name (OwnerUserName).
/// </summary>
/// <remarks>
/// The step only translates: it turns each ticket board into a board of tickets and runs the Boards building block's
/// own <c>Boards</c> step with them. Boards are imported, and their rules enforced, by the one feature that owns them, so
/// a ticket board from a recipe is held to the same rules as any other board.
/// </remarks>
internal sealed class TicketBoardsRecipeStep : NamedRecipeStepHandler
{
    /// <summary>
    /// The name of the step's list of records.
    /// </summary>
    public const string EntriesName = "Boards";

    /// <summary>
    /// The name of a ticket board's query in the step.
    /// </summary>
    public const string QueryProperty = "Query";

    private readonly IServiceProvider _serviceProvider;

    /// <summary>
    /// Initializes a new instance of the <see cref="TicketBoardsRecipeStep"/> class.
    /// </summary>
    /// <param name="serviceProvider">The services the Boards step is resolved from when the step runs.</param>
    public TicketBoardsRecipeStep(IServiceProvider serviceProvider)
        : base(TicketsConstants.RecipeSteps.Boards)
    {
        _serviceProvider = serviceProvider;
    }

    /// <inheritdoc/>
    protected override async Task HandleAsync(RecipeExecutionContext context)
    {
        var boards = new JsonArray();

        foreach (var entry in CatalogRecipeSections.Section(context.Step, EntriesName))
        {
            if (!TicketRecipeIds.CanImport(context.Name, entry, context))
            {
                continue;
            }

            // A board of this step is always a board of tickets; its query is the board's filter. A board updated
            // without a query keeps the one it has.
            var board = entry.DeepClone().AsObject();

            board[nameof(Board.Source)] = TicketBoardSource.SourceKind;

            if (board.Remove(QueryProperty, out var query))
            {
                board[nameof(Board.Filter)] = query is JsonObject ? query : new JsonObject();
            }

            boards.Add(board);
        }

        if (boards.Count == 0)
        {
            return;
        }

        // The Boards step reads its boards from a member of the same name as this step's.
        var boardsStep = new RecipeExecutionContext
        {
            ExecutionId = context.ExecutionId,
            Name = BoardsConstants.RecipeStepName,
            Step = new JsonObject
            {
                ["name"] = BoardsConstants.RecipeStepName,
                [EntriesName] = boards,
            },
        };

        // Resolved when the step runs: this step is one of the recipe step handlers itself.
        foreach (var handler in _serviceProvider.GetServices<IRecipeStepHandler>())
        {
            await handler.ExecuteAsync(boardsStep);
        }

        foreach (var error in boardsStep.Errors)
        {
            context.Errors.Add(error);
        }
    }
}
