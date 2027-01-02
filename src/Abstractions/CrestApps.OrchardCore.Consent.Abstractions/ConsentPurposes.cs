namespace CrestApps.OrchardCore.Consent;

/// <summary>
/// Well-known reasons the site contacts a person. The list is open: a module may use its own purpose string. An
/// opt-out with a purpose blocks queries for that purpose; an opt-out with no purpose blocks every purpose; a query with
/// no purpose asks only whether every purpose is blocked.
/// </summary>
public static class ConsentPurposes
{
    /// <summary>
    /// Marketing: newsletters, campaigns, offers. A person who stops marketing can still be sent what they asked for
    /// (a confirmation, an order notice, a reply to their question).
    /// </summary>
    public const string Marketing = "Marketing";

    /// <summary>
    /// Something the person wants to know that sells nothing, such as a reminder of an appointment or a school closure.
    /// </summary>
    public const string Informational = "Informational";

    /// <summary>
    /// Something about a deal the person made, such as an order, a delivery or a visit.
    /// </summary>
    public const string Transactional = "Transactional";

    /// <summary>
    /// The person asked to be called back. It needs the request as evidence.
    /// </summary>
    public const string RequestedCallback = "RequestedCallback";

    /// <summary>
    /// An answer inside a conversation the person takes part in.
    /// </summary>
    public const string ConversationReply = "ConversationReply";

    /// <summary>
    /// A code the person needs to sign in or to confirm something they just did.
    /// </summary>
    public const string SecurityCode = "SecurityCode";

    /// <summary>
    /// Bringing somebody into a call the person is in: a transfer, a consultation or a conference.
    /// </summary>
    public const string ServiceTransfer = "ServiceTransfer";

    /// <summary>
    /// What the law asks to send, such as the confirmation that a stop was received.
    /// </summary>
    public const string ComplianceReply = "ComplianceReply";
}
