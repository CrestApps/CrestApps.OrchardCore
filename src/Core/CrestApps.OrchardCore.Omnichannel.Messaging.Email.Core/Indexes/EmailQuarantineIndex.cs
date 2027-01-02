using CrestApps.OrchardCore.Omnichannel.Messaging.Email.Models;
using YesSql.Indexes;

namespace CrestApps.OrchardCore.Omnichannel.Messaging.Email.Indexes;

/// <summary>
/// Indexes a quarantined email, for the quarantine list and the pruning task.
/// </summary>
public sealed class EmailQuarantineIndex : MapIndex
{
    /// <summary>
    /// The longest cause or holder kept.
    /// </summary>
    public const int NameLength = 64;

    /// <summary>
    /// The longest subject kept in the index.
    /// </summary>
    public const int SubjectLength = 255;

    /// <summary>
    /// Gets or sets the identifier of the quarantined email.
    /// </summary>
    public string ItemId { get; set; }

    /// <summary>
    /// Gets or sets the identifier of the address the email was sent to.
    /// </summary>
    public string AddressId { get; set; }

    /// <summary>
    /// Gets or sets the sender, in its canonical form.
    /// </summary>
    public string Sender { get; set; }

    /// <summary>
    /// Gets or sets the subject, cut to <see cref="SubjectLength"/>.
    /// </summary>
    public string Subject { get; set; }

    /// <summary>
    /// Gets or sets the cause.
    /// </summary>
    public string Cause { get; set; }

    /// <summary>
    /// Gets or sets what became of the email, as the numeric value of <see cref="EmailQuarantineStatus"/>.
    /// </summary>
    public int Status { get; set; }

    /// <summary>
    /// Gets or sets when the email was quarantined.
    /// </summary>
    public DateTime QuarantinedUtc { get; set; }
}
