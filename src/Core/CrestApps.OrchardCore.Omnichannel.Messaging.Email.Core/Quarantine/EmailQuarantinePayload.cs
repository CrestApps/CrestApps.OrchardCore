using System.Text.Json;
using CrestApps.OrchardCore.Emails;
using CrestApps.OrchardCore.Omnichannel.Core.Models;
using CrestApps.OrchardCore.Omnichannel.Messaging.Email.Inbound;
using CrestApps.OrchardCore.Omnichannel.Messaging.Email.Models;

namespace CrestApps.OrchardCore.Omnichannel.Messaging.Email.Quarantine;

/// <summary>
/// Keeps an inbound email with its quarantine record, so a release receives it as it arrived. Files larger than
/// <see cref="MaxKeptAttachmentBytes"/> together are left out, so one large email cannot bloat the quarantine; the record
/// says so.
/// </summary>
public static class EmailQuarantinePayload
{
    /// <summary>
    /// The most bytes of files kept with a quarantined email.
    /// </summary>
    public const long MaxKeptAttachmentBytes = 5L * 1024 * 1024;

    /// <summary>
    /// Makes the quarantine record of an email the receiver holds back.
    /// </summary>
    /// <param name="email">The email.</param>
    /// <param name="messageId">Its <c>Message-ID</c>.</param>
    /// <param name="address">The address it was sent to.</param>
    /// <param name="source">The source it came from.</param>
    /// <param name="cause">Why it is held back.</param>
    /// <param name="detail">More about the cause.</param>
    /// <returns>The record, ready to be quarantined.</returns>
    public static EmailQuarantineItem Create(InboundEmail email, string messageId, OmnichannelChannelEndpoint address, string source, string cause, string detail)
    {
        ArgumentNullException.ThrowIfNull(email);
        ArgumentNullException.ThrowIfNull(address);

        var total = email.Attachments.Sum(file => (long)(file?.Content?.Length ?? 0));
        var dropped = total > MaxKeptAttachmentBytes;
        var kept = dropped ? CopyWithoutFiles(email) : email;

        return new EmailQuarantineItem
        {
            AddressId = address.ItemId,
            ServiceAddress = address.Value,
            Sender = EmailAddresses.Normalize(email.From?.Address),
            SenderName = email.From?.Name,
            Subject = email.Subject,
            MessageId = messageId,
            Cause = cause,
            Detail = detail,
            Source = source,
            Holder = EmailQuarantineHolders.Receiver,
            Payload = JsonSerializer.Serialize(kept),
            AttachmentsDropped = dropped,
        };
    }

    /// <summary>
    /// Reads the email a quarantine record keeps.
    /// </summary>
    /// <param name="item">The record.</param>
    /// <returns>The email, or <see langword="null"/> when it keeps none.</returns>
    public static InboundEmail Read(EmailQuarantineItem item)
        => string.IsNullOrEmpty(item?.Payload) ? null : JsonSerializer.Deserialize<InboundEmail>(item.Payload);

    private static InboundEmail CopyWithoutFiles(InboundEmail email)
        => new()
        {
            From = email.From,
            ReplyTo = email.ReplyTo,
            To = email.To,
            Cc = email.Cc,
            DeliveredTo = email.DeliveredTo,
            Subject = email.Subject,
            TextBody = email.TextBody,
            HtmlBody = email.HtmlBody,
            StrippedReply = email.StrippedReply,
            MessageId = email.MessageId,
            InReplyTo = email.InReplyTo,
            References = email.References,
            Date = email.Date,
            Headers = email.Headers,
            IsFromDomainAuthenticated = email.IsFromDomainAuthenticated,
        };
}

/// <summary>
/// Releases the emails the inbound receiver held back: each is received again, without the sender throttle.
/// </summary>
public sealed class ReceiverQuarantineReleaseHandler : IEmailQuarantineReleaseHandler
{
    private readonly IServiceProvider _services;

    /// <summary>
    /// Initializes a new instance of the <see cref="ReceiverQuarantineReleaseHandler"/> class.
    /// </summary>
    /// <param name="services">The services the receiver is resolved from when an email is released; the receiver itself
    /// quarantines through the quarantine that holds this handler, so it is not taken eagerly.</param>
    public ReceiverQuarantineReleaseHandler(IServiceProvider services)
    {
        _services = services;
    }

    /// <inheritdoc/>
    public string Holder => EmailQuarantineHolders.Receiver;

    /// <inheritdoc/>
    public async Task<bool> ReleaseAsync(EmailQuarantineItem item, CancellationToken cancellationToken = default)
    {
        if (EmailQuarantinePayload.Read(item) is not { } email)
        {
            return false;
        }

        var receiver = (IEmailInboundReceiver)_services.GetService(typeof(IEmailInboundReceiver));

        if (receiver is null)
        {
            return false;
        }

        var result = await receiver.ReceiveReleasedAsync(email, item.Source, cancellationToken);

        return result.Status is EmailInboundStatus.Accepted or EmailInboundStatus.Duplicate;
    }
}
