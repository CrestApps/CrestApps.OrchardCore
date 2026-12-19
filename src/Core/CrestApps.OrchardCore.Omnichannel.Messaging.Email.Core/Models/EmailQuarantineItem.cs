using CrestApps.Core.Models;

namespace CrestApps.OrchardCore.Omnichannel.Messaging.Email.Models;

/// <summary>
/// An inbound email held back instead of being received, with its cause, so a person can look at it and release it or
/// dismiss it. The email itself is kept with it, so a release receives it as it arrived.
/// </summary>
public sealed class EmailQuarantineItem : CatalogItem
{
    /// <summary>
    /// Gets or sets the identifier of the business's address the email was sent to.
    /// </summary>
    public string AddressId { get; set; }

    /// <summary>
    /// Gets or sets the business's address the email was sent to.
    /// </summary>
    public string ServiceAddress { get; set; }

    /// <summary>
    /// Gets or sets the sender's address, in its canonical lower-case form.
    /// </summary>
    public string Sender { get; set; }

    /// <summary>
    /// Gets or sets the sender's display name.
    /// </summary>
    public string SenderName { get; set; }

    /// <summary>
    /// Gets or sets the subject.
    /// </summary>
    public string Subject { get; set; }

    /// <summary>
    /// Gets or sets the email's <c>Message-ID</c>.
    /// </summary>
    public string MessageId { get; set; }

    /// <summary>
    /// Gets or sets why the email was quarantined (see <see cref="EmailQuarantineCauses"/>; other modules add their own).
    /// </summary>
    public string Cause { get; set; }

    /// <summary>
    /// Gets or sets more about the cause, such as how many emails the sender sent in the window.
    /// </summary>
    public string Detail { get; set; }

    /// <summary>
    /// Gets or sets the source the email came from, such as <c>imap</c> or <c>mime</c>.
    /// </summary>
    public string Source { get; set; }

    /// <summary>
    /// Gets or sets who holds the email and releases it: <see cref="EmailQuarantineHolders.Receiver"/> for an email held
    /// before it was received, or the name another module registered an <c>IEmailQuarantineReleaseHandler</c> under.
    /// </summary>
    public string Holder { get; set; }

    /// <summary>
    /// Gets or sets the held email as JSON: the received <c>InboundEmail</c> for the receiver, or what the holder keeps.
    /// </summary>
    public string Payload { get; set; }

    /// <summary>
    /// Gets or sets a value indicating whether the email's files were too large to keep, so a release receives it
    /// without them.
    /// </summary>
    public bool AttachmentsDropped { get; set; }

    /// <summary>
    /// Gets or sets what became of the email.
    /// </summary>
    public EmailQuarantineStatus Status { get; set; }

    /// <summary>
    /// Gets or sets when the email was quarantined.
    /// </summary>
    public DateTime QuarantinedUtc { get; set; }

    /// <summary>
    /// Gets or sets when it was released or dismissed.
    /// </summary>
    public DateTime? DecidedUtc { get; set; }

    /// <summary>
    /// Gets or sets the user name of whoever released or dismissed it, or <see langword="null"/> for a workflow.
    /// </summary>
    public string DecidedBy { get; set; }
}

/// <summary>
/// What became of a quarantined email.
/// </summary>
public enum EmailQuarantineStatus
{
    /// <summary>
    /// Held, waiting for a person.
    /// </summary>
    Held = 0,

    /// <summary>
    /// Released: received as if it had just arrived.
    /// </summary>
    Released = 1,

    /// <summary>
    /// Dismissed: never received.
    /// </summary>
    Dismissed = 2,
}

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

/// <summary>
/// The holders of quarantined email the email channel knows.
/// </summary>
public static class EmailQuarantineHolders
{
    /// <summary>
    /// The inbound receiver, which held the email before it was received.
    /// </summary>
    public const string Receiver = "Receiver";
}
