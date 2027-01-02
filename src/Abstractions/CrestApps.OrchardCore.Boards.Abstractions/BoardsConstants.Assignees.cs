namespace CrestApps.OrchardCore.Boards;

static partial class BoardsConstants
{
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
}
