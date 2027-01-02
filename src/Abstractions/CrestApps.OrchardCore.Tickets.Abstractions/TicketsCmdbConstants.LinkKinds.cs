namespace CrestApps.OrchardCore.Tickets;

static partial class TicketsCmdbConstants
{
    /// <summary>
    /// The link kinds of the features.
    /// </summary>
    public static class LinkKinds
    {
        /// <summary>
        /// The ticket affects the linked asset, such as an incident on a server or a change to a firewall.
        /// </summary>
        public const string AffectsAsset = "AffectsAsset";

        /// <summary>
        /// The inverse of <see cref="AffectsAsset"/>, read from the asset.
        /// </summary>
        public const string AffectedByTicket = "AffectedByTicket";

        /// <summary>
        /// The ticket (an incident or a problem) was caused by the linked change.
        /// </summary>
        public const string CausedBy = "CausedBy";

        /// <summary>
        /// The inverse of <see cref="CausedBy"/>, read from the change.
        /// </summary>
        public const string Caused = "Caused";

        /// <summary>
        /// The change implements the linked ticket, such as the fix of a problem or a request.
        /// </summary>
        public const string Implements = "Implements";

        /// <summary>
        /// The inverse of <see cref="Implements"/>, read from the ticket implemented.
        /// </summary>
        public const string ImplementedBy = "ImplementedBy";
    }
}
