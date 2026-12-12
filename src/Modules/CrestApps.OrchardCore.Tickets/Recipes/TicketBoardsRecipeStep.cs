using System.Text.Json.Nodes;
using CrestApps.Core.Services;
using CrestApps.OrchardCore.Boards.Models;
using CrestApps.OrchardCore.Core.Recipes;
using CrestApps.OrchardCore.Tickets.Boards;
using OrchardCore.Recipes.Models;

namespace CrestApps.OrchardCore.Tickets.Recipes;

/// <summary>
/// Creates or updates ticket boards, matched by id, as boards of the Boards building block whose source is tickets. A
/// board's <c>Query</c> (which tickets it shows) becomes the board's filter; a personal board names its owner by user
/// name (OwnerUserName).
/// </summary>
internal sealed class TicketBoardsRecipeStep : CatalogRecipeStep<Board>
{
    /// <summary>
    /// The name of the step's list of records.
    /// </summary>
    public const string EntriesName = "Boards";

    /// <summary>
    /// The name of a ticket board's query in the step.
    /// </summary>
    public const string QueryProperty = "Query";

    /// <summary>
    /// Initializes a new instance of the <see cref="TicketBoardsRecipeStep"/> class.
    /// </summary>
    /// <param name="manager">The boards.</param>
    public TicketBoardsRecipeStep(ICatalogManager<Board> manager)
        : base(TicketsConstants.RecipeSteps.Boards, EntriesName, manager)
    {
    }

    /// <inheritdoc/>
    protected override bool CanImport(JsonObject token, RecipeExecutionContext context)
    {
        if (!TicketRecipeIds.CanImport(context.Name, token, context))
        {
            return false;
        }

        // A board of this step is always a board of tickets; its query is the board's filter. A board updated without a
        // query keeps the one it has.
        token[nameof(Board.Source)] = TicketBoardSource.SourceKind;

        if (token.Remove(QueryProperty, out var query))
        {
            token[nameof(Board.Filter)] = query is JsonObject ? query : new JsonObject();
        }

        return true;
    }
}
