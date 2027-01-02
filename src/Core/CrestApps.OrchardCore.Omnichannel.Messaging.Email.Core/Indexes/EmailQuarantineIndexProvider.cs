using CrestApps.OrchardCore.Omnichannel.Messaging.Email.Models;
using YesSql.Indexes;

namespace CrestApps.OrchardCore.Omnichannel.Messaging.Email.Indexes;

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
