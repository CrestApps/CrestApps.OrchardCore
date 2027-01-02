using System.Globalization;
using CrestApps.Core.Security;
using CrestApps.OrchardCore.Consent.Core;
using CrestApps.OrchardCore.Consent.Core.Indexes;
using CrestApps.OrchardCore.Consent.Core.Models;
using CrestApps.OrchardCore.Consent.StopRequests;
using CrestApps.OrchardCore.PersonalData;
using CrestApps.OrchardCore.PhoneNumbers;
using YesSql;

namespace CrestApps.OrchardCore.Consent.Services;

/// <summary>
/// Exports the stops a person asked for and the messages that may have been one. On erasure the proof stays without the
/// address, and what the person wrote is removed.
/// </summary>
internal sealed class ConsentChangePersonalDataContributor : IPersonalDataContributor
{
    public const string ChangeKind = "ConsentChange";
    public const string StopRequestKind = "StopRequest";

    private readonly IStopRequestService _requests;
    private readonly ISession _session;
    private readonly IKeyedHasher _hasher;
    private readonly IPhoneNumberService _phoneNumbers;

    public ConsentChangePersonalDataContributor(
        IStopRequestService requests,
        ISession session,
        IKeyedHasher hasher,
        IPhoneNumberService phoneNumbers)
    {
        _requests = requests;
        _session = session;
        _hasher = hasher;
        _phoneNumbers = phoneNumbers;
    }

    public async Task ExportAsync(PersonalDataExportContext context, CancellationToken cancellationToken = default)
    {
        ArgumentNullException.ThrowIfNull(context);

        foreach (var address in GetAddresses(context.Subject))
        {
            foreach (var record in await FindChangesAsync(address, cancellationToken))
            {
                var exported = context.Add(ChangeKind, record.ItemId, record.Notice.Channel, record.Notice.ReceivedUtc);

                exported.Fields[nameof(ConsentChangeNotice.Address)] = record.Notice.Address;
                exported.Fields[nameof(ConsentChangeNotice.OptedOut)] = record.Notice.OptedOut.ToString();
                exported.Fields[nameof(ConsentChangeNotice.Purpose)] = record.Notice.Purpose;
                exported.Fields[nameof(ConsentChangeNotice.ReceivedOn)] = record.Notice.ReceivedOn;
                exported.Fields[nameof(ConsentChangeNotice.ReceivedUtc)] = Write(record.Notice.ReceivedUtc);
                exported.Fields[nameof(ConsentChangeNotice.HonoredUtc)] = Write(record.Notice.HonoredUtc);
            }

            foreach (var request in await _requests.FindAsync(address, cancellationToken))
            {
                var exported = context.Add(StopRequestKind, request.ItemId, request.Channel, request.ReceivedUtc);

                exported.Fields[nameof(StopRequest.Address)] = request.Address;
                exported.Fields[nameof(StopRequest.Text)] = request.Text;
                exported.Fields[nameof(StopRequest.State)] = request.State.ToString();
                exported.Fields[nameof(StopRequest.ReceivedUtc)] = Write(request.ReceivedUtc);
            }
        }
    }

    public async Task AnonymizeAsync(PersonalDataAnonymizeContext context, CancellationToken cancellationToken = default)
    {
        ArgumentNullException.ThrowIfNull(context);

        var changes = 0;
        var requests = 0;

        foreach (var address in GetAddresses(context.Subject))
        {
            var hash = _hasher.Hash("Consent.Address", address);

            foreach (var record in await FindChangesAsync(address, cancellationToken))
            {
                record.Notice.Address = hash;
                record.Notice.ContactId = null;
                await _session.SaveAsync(record, cancellationToken: cancellationToken);
                changes++;
            }

            foreach (var request in await _requests.FindAsync(address, cancellationToken))
            {
                // One nobody read yet can't be read any more; the person is not contacted after an erasure anyway.
                request.State = request.State == StopRequestState.Open ? StopRequestState.NotAStop : request.State;
                request.Address = hash;
                request.Text = null;
                request.ContactId = null;
                await _session.SaveAsync(request, cancellationToken: cancellationToken);
                requests++;
            }
        }

        context.Result.Count(ChangeKind, changes);
        context.Result.Count(StopRequestKind, requests);
    }

    private async Task<IReadOnlyList<ConsentChangeRecord>> FindChangesAsync(string address, CancellationToken cancellationToken)
        => (await _session
            .Query<ConsentChangeRecord, ConsentChangeRecordIndex>(index => index.Address == address)
            .ListAsync(cancellationToken)).ToArray();

    // The addresses as they are kept: numbers in E.164 form, e-mail addresses in the form a consent keeps.
    private HashSet<string> GetAddresses(PersonalDataSubject subject)
        => subject.Emails
            .Select(email => ConsentAddresses.Normalize(ConsentChannels.Email, email))
            .Concat(subject.PhoneNumbers.Select(number => PhoneNumberNormalization.ToE164OrTrimmed(number, _phoneNumbers)))
            .Where(address => !string.IsNullOrEmpty(address))
            .ToHashSet(StringComparer.Ordinal);

    private static string Write(DateTime value)
        => DateTime.SpecifyKind(value, DateTimeKind.Utc).ToString("O", CultureInfo.InvariantCulture);
}
