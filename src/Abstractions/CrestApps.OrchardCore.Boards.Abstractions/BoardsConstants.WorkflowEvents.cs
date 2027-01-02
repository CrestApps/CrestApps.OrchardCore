namespace CrestApps.OrchardCore.Boards;

static partial class BoardsConstants
{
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
