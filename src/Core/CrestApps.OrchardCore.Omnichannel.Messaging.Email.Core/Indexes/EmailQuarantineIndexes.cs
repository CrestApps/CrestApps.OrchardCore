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

/// <summary>
/// Indexes the arrival times one sender's emails to one address, which the sender throttle counts.
/// </summary>
public sealed class EmailInboundSenderWindowIndex : MapIndex
{
    /// <summary>
    /// Gets or sets the record's identifier, made from the address and a hash of the sender.
    /// </summary>
    public string ItemId { get; set; }

    /// <summary>
    /// Gets or sets when the sender's newest email arrived.
    /// </summary>
    public DateTime LastReceivedUtc { get; set; }
}

/// <summary>
/// Maps <see cref="EmailQuarantineItem"/> to <see cref="EmailQuarantineIndex"/>.
/// </summary>
public sealed class EmailQuarantineIndexProvider : IndexProvider<EmailQuarantineItem>
{
    /// <summary>
    /// Initializes a new instance of the <see cref="EmailQuarantineIndexProvider"/> class.
    /// </summary>
    public EmailQuarantineIndexProvider()
    {
        CollectionName = EmailChannelConstants.DeliverabilityCollectionName;
    }

    /// <inheritdoc/>
    public override void Describe(DescribeContext<EmailQuarantineItem> context)
        => context
            .For<EmailQuarantineIndex>()
            .ExclusiveToDocumentType()
            .SingleRecordPerDocument()
            .Map(item => new EmailQuarantineIndex
            {
                ItemId = item.ItemId,
                AddressId = EmailDeliveryLogIndexProvider.Truncate(item.AddressId, EmailDeliveryLogIndex.AddressIdLength),
                Sender = EmailDeliveryLogIndexProvider.Truncate(item.Sender, EmailDeliveryLogIndex.RecipientLength),
                Subject = EmailDeliveryLogIndexProvider.Truncate(item.Subject, EmailQuarantineIndex.SubjectLength),
                Cause = EmailDeliveryLogIndexProvider.Truncate(item.Cause, EmailQuarantineIndex.NameLength),
                Status = (int)item.Status,
                QuarantinedUtc = item.QuarantinedUtc,
            });
}

/// <summary>
/// Maps <see cref="EmailInboundSenderWindow"/> to <see cref="EmailInboundSenderWindowIndex"/>.
/// </summary>
public sealed class EmailInboundSenderWindowIndexProvider : IndexProvider<EmailInboundSenderWindow>
{
    /// <summary>
    /// Initializes a new instance of the <see cref="EmailInboundSenderWindowIndexProvider"/> class.
    /// </summary>
    public EmailInboundSenderWindowIndexProvider()
    {
        CollectionName = EmailChannelConstants.DeliverabilityCollectionName;
    }

    /// <inheritdoc/>
    public override void Describe(DescribeContext<EmailInboundSenderWindow> context)
        => context
            .For<EmailInboundSenderWindowIndex>()
            .ExclusiveToDocumentType()
            .SingleRecordPerDocument()
            .Map(window => new EmailInboundSenderWindowIndex
            {
                ItemId = window.ItemId,
                LastReceivedUtc = window.LastReceivedUtc,
            });
}
