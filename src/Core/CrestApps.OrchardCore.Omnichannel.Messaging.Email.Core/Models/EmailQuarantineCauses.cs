namespace CrestApps.OrchardCore.Omnichannel.Messaging.Email.Models;

/// <summary>
/// The causes the email channel quarantines an email for. The value is an open string; other modules add theirs.
/// </summary>
public static class EmailQuarantineCauses
{
    /// <summary>
    /// The sender sent the address more emails in the window than the address's throttle allows.
    /// </summary>
    public const string SenderThrottled = "SenderThrottled";

    /// <summary>
    /// The email was sent by a machine (an out-of-office, a bulk or list mail, an auto-reply), not a person.
    /// </summary>
    public const string AutomaticMail = "AutomaticMail";

    /// <summary>
    /// The feature that takes the address's mail (an <c>IEmailInboundConsumer</c>, such as the service desk) refused the
    /// email, such as a reply the ticket it names can no longer take; the item's detail says why.
    /// </summary>
    public const string Refused = "Refused";
}
