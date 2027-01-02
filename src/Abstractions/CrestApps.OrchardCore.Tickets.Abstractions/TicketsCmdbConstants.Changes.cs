namespace CrestApps.OrchardCore.Tickets;

static partial class TicketsCmdbConstants
{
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
}
