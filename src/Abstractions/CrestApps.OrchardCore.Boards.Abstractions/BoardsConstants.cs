namespace CrestApps.OrchardCore.Boards;

/// <summary>
/// The constants of the Boards module.
/// </summary>
public static partial class BoardsConstants
{
    /// <summary>
    /// The YesSql collection boards are kept in.
    /// </summary>
    public const string CollectionName = "Boards";

    /// <summary>
    /// The name of the recipe step and deployment step.
    /// </summary>
    public const string RecipeStepName = "Boards";

    /// <summary>
    /// The member of a board's recipe JSON that names its owner by user name, since a user id differs from site to
    /// site.
    /// </summary>
    public const string OwnerUserNameProperty = "OwnerUserName";

    /// <summary>
    /// The most cards a column shows; the header still counts them all.
    /// </summary>
    public const int CardsPerColumn = 50;
}
