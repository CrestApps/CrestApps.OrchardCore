namespace CrestApps.OrchardCore.Tickets.Email;

/// <summary>
/// The names of the Tickets E-mail bridge.
/// </summary>
public static class TicketsEmailConstants
{
    /// <summary>
    /// The feature.
    /// </summary>
    public const string Feature = "CrestApps.OrchardCore.Tickets.Email";

    /// <summary>
    /// The channel a ticket or a reply that came by e-mail has (<see cref="CrestApps.OrchardCore.Tickets.Models.TicketPart.Channel"/>).
    /// </summary>
    public const string Channel = "Email";

    /// <summary>
    /// The holder name of the e-mails the feature quarantines, which it receives again when they are released.
    /// </summary>
    public const string QuarantineHolder = "Tickets";

    /// <summary>
    /// The recipe and deployment step of the e-mail addresses.
    /// </summary>
    public const string RecipeStep = "TicketEmailAddresses";

    /// <summary>
    /// The purpose the reference of a ticket is signed for.
    /// </summary>
    public const string ReferencePurpose = "Tickets.Email.Reference";

    /// <summary>
    /// The property of a reply's timeline entry that holds the e-mail's <c>Message-ID</c>.
    /// </summary>
    public const string MessageIdProperty = "Email.MessageId";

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
