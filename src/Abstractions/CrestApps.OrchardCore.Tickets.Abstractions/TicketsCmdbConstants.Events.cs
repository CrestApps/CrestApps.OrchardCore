namespace CrestApps.OrchardCore.Tickets;

static partial class TicketsCmdbConstants
{
    /// <summary>
    /// The workflow events of changes.
    /// </summary>
    public static class Events
    {
        /// <summary>
        /// A change was submitted.
        /// </summary>
        public const string ChangeSubmitted = "ChangeSubmitted";

        /// <summary>
        /// Every CAB stage approved a change.
        /// </summary>
        public const string ChangeApproved = "ChangeApproved";

        /// <summary>
        /// A CAB stage rejected a change.
        /// </summary>
        public const string ChangeRejected = "ChangeRejected";

        /// <summary>
        /// A change was implemented.
        /// </summary>
        public const string ChangeImplemented = "ChangeImplemented";

        /// <summary>
        /// A change failed and was backed out.
        /// </summary>
        public const string ChangeBackedOut = "ChangeBackedOut";

        /// <summary>
        /// A change moved to another state.
        /// </summary>
        public const string ChangeStateChanged = "ChangeStateChanged";
    }
}
