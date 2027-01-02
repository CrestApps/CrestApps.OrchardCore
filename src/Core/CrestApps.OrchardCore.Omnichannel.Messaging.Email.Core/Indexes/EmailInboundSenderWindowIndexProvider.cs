using CrestApps.OrchardCore.Omnichannel.Messaging.Email.Models;
using YesSql.Indexes;

namespace CrestApps.OrchardCore.Omnichannel.Messaging.Email.Indexes;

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
