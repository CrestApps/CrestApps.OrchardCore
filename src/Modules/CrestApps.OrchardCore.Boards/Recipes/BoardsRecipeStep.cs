using CrestApps.Core.Services;
using CrestApps.OrchardCore.Boards.Models;
using CrestApps.OrchardCore.Core.Recipes;

namespace CrestApps.OrchardCore.Boards.Recipes;

/// <summary>
/// Creates or updates boards, matched by <c>ItemId</c> (board names are not unique: two people may each keep a board
/// called "My work"). A personal board names its owner by user name (<c>OwnerUserName</c>).
/// </summary>
internal sealed class BoardsRecipeStep : CatalogRecipeStep<Board>
{
    /// <summary>
    /// The name of the step's list of boards.
    /// </summary>
    public const string EntriesName = "Boards";

    /// <summary>
    /// Initializes a new instance of the <see cref="BoardsRecipeStep"/> class.
    /// </summary>
    /// <param name="manager">The boards.</param>
    public BoardsRecipeStep(ICatalogManager<Board> manager)
        : base(BoardsConstants.RecipeStepName, EntriesName, manager)
    {
    }
}
