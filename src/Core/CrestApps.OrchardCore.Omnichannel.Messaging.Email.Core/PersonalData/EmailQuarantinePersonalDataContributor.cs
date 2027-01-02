using CrestApps.OrchardCore.Emails;
using CrestApps.OrchardCore.Omnichannel.Messaging.Email.Indexes;
using CrestApps.OrchardCore.Omnichannel.Messaging.Email.Models;
using CrestApps.OrchardCore.PersonalData;
using YesSql;
using YesSql.Services;

namespace CrestApps.OrchardCore.Omnichannel.Messaging.Email.PersonalData;

/// <summary>
/// The e-mails held in the inbound quarantine from a person's addresses, in a personal data request: an export lists
/// each held e-mail with why it was held and what was decided; an erasure deletes them, because a held e-mail is a copy
/// that was never received and nothing else depends on it.
/// </summary>
internal sealed class EmailQuarantinePersonalDataContributor : IPersonalDataContributor
{
    public const string QuarantinedEmailKind = "QuarantinedEmail";

    // A privacy request reads at most this many held e-mails.
    private const int MaxRecords = 5_000;

    private const string Collection = EmailChannelConstants.DeliverabilityCollectionName;

    private readonly ISession _session;

    public EmailQuarantinePersonalDataContributor(ISession session)
    {
        _session = session;
    }

    public async Task ExportAsync(PersonalDataExportContext context, CancellationToken cancellationToken = default)
    {
        ArgumentNullException.ThrowIfNull(context);

        foreach (var item in await ListAsync(context.Subject, cancellationToken))
        {
            var record = context.Add(QuarantinedEmailKind, item.ItemId, item.Subject ?? item.Cause, item.QuarantinedUtc);

            record.Fields[nameof(EmailQuarantineItem.Sender)] = item.Sender;
            record.Fields[nameof(EmailQuarantineItem.SenderName)] = item.SenderName;
            record.Fields[nameof(EmailQuarantineItem.ServiceAddress)] = item.ServiceAddress;
            record.Fields[nameof(EmailQuarantineItem.Subject)] = item.Subject;
            record.Fields[nameof(EmailQuarantineItem.Cause)] = item.Cause;
            record.Fields[nameof(EmailQuarantineItem.Detail)] = item.Detail;
            record.Fields[nameof(EmailQuarantineItem.Status)] = item.Status.ToString();
        }
    }

    public async Task AnonymizeAsync(PersonalDataAnonymizeContext context, CancellationToken cancellationToken = default)
    {
        ArgumentNullException.ThrowIfNull(context);

        foreach (var item in await ListAsync(context.Subject, cancellationToken))
        {
            _session.Delete(item, Collection);
            context.Result.Count(QuarantinedEmailKind);
        }
    }

    // The quarantine keeps the sender in its canonical form.
    private async Task<IEnumerable<EmailQuarantineItem>> ListAsync(PersonalDataSubject subject, CancellationToken cancellationToken)
    {
        var senders = EmailAddresses.WithCanonicalForms(subject.Emails)
            .Select(EmailAddresses.Normalize)
            .Where(sender => !string.IsNullOrEmpty(sender))
            .Distinct(StringComparer.OrdinalIgnoreCase)
            .ToArray();

        if (senders.Length == 0)
        {
            return [];
        }

        return await _session.Query<EmailQuarantineItem, EmailQuarantineIndex>(index => index.Sender.IsIn(senders), collection: Collection)
            .OrderBy(index => index.QuarantinedUtc)
            .Take(MaxRecords)
            .ListAsync(cancellationToken);
    }
}
