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
