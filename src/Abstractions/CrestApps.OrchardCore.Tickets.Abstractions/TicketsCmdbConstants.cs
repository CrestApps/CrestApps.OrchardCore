namespace CrestApps.OrchardCore.Tickets;

/// <summary>
/// The names of the configuration management features of tickets: tickets linked to the assets they affect, and
/// changes. They are stored on records and links, so they never change.
/// </summary>
public static class TicketsCmdbConstants
{
    /// <summary>
    /// The record kind of an asset, as the Assets module names it.
    /// </summary>
    public const string AssetRecordKind = "Asset";

    /// <summary>
    /// The feature ids.
    /// </summary>
    public static class Features
    {
        /// <summary>
        /// Tickets Assets: tickets linked to the assets they affect.
        /// </summary>
        public const string Assets = "CrestApps.OrchardCore.Tickets.Assets";

        /// <summary>
        /// Tickets Changes: ticket types flagged as changes, with risk, CAB approval and a change calendar.
        /// </summary>
        public const string Changes = "CrestApps.OrchardCore.Tickets.Changes";
    }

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

    /// <summary>
    /// The names of changes.
    /// </summary>
    public static class Changes
    {
        /// <summary>
        /// The content part that makes a ticket type a change type.
        /// </summary>
        public const string PartName = "ChangePart";

        /// <summary>
        /// The content type of changes the feature creates.
        /// </summary>
        public const string ContentType = "Change";

        /// <summary>
        /// The approval type of changes (a request's <c>SubjectKind</c>).
        /// </summary>
        public const string ApprovalType = "Change";

        /// <summary>
        /// The calendar type of the change calendar.
        /// </summary>
        public const string CalendarType = "Changes";

        /// <summary>
        /// The calendar event type of a scheduled change.
        /// </summary>
        public const string CalendarEventType = "Change";

        /// <summary>
        /// The source of the change calendar and its events.
        /// </summary>
        public const string CalendarSource = "Changes";

        /// <summary>
        /// The source id of the one change calendar.
        /// </summary>
        public const string CalendarSourceId = "change-calendar";
    }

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
