namespace CrestApps.OrchardCore.Boards;

/// <summary>
/// The constants of the Boards module.
/// </summary>
public static class BoardsConstants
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

    /// <summary>
    /// The feature identifiers.
    /// </summary>
    public static class Features
    {
        /// <summary>
        /// Boards.
        /// </summary>
        public const string Boards = "CrestApps.OrchardCore.Boards";
    }

    /// <summary>
    /// The values of <see cref="Models.BoardFilter.Assignee"/> that do not name a user.
    /// </summary>
    public static class Assignees
    {
        /// <summary>
        /// The user looking at the board.
        /// </summary>
        public const string Me = "me";

        /// <summary>
        /// Nobody.
        /// </summary>
        public const string Unassigned = "none";
    }

    /// <summary>
    /// The workflow events of boards, by name.
    /// </summary>
    public static class WorkflowEvents
    {
        /// <summary>
        /// A board was created.
        /// </summary>
        public const string BoardCreated = "BoardCreatedEvent";

        /// <summary>
        /// A board was changed.
        /// </summary>
        public const string BoardUpdated = "BoardUpdatedEvent";

        /// <summary>
        /// A board was deleted.
        /// </summary>
        public const string BoardDeleted = "BoardDeletedEvent";

        /// <summary>
        /// A card was moved to another column.
        /// </summary>
        public const string CardMoved = "BoardCardMovedEvent";
    }
}
