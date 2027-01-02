namespace CrestApps.OrchardCore.Tickets.Email;

static partial class TicketsEmailConstants
{
    /// <summary>
    /// The names of the workflow events.
    /// </summary>
    public static class Events
    {
        /// <summary>
        /// An e-mail address was mapped, changed or unmapped.
        /// </summary>
        public const string AddressChanged = "TicketEmailAddressChangedEvent";

        /// <summary>
        /// An e-mail was added to a ticket: it opened one, or replied on one.
        /// </summary>
        public const string EmailReceived = "TicketEmailReceivedEvent";
    }
}
