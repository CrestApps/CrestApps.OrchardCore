using System.Globalization;
using CrestApps.Core.Security;
using CrestApps.OrchardCore.OutboundRules.Core.Indexes;
using CrestApps.OrchardCore.OutboundRules.Core.Models;
using CrestApps.OrchardCore.OutboundRules.Core.Services;
using CrestApps.OrchardCore.PersonalData;
using CrestApps.OrchardCore.PhoneNumbers;
using Microsoft.Extensions.Logging;
using YesSql;
using YesSql.Services;

namespace CrestApps.OrchardCore.OutboundRules.Services;

/// <summary>
/// Exports the decisions about a person's numbers, and takes the number out of them when the person's data is erased.
/// What every rule said stays: the site has to be able to show that a contact was allowed. The number is replaced by a
/// hash made with the site's own key, so somebody who already knows the number can still find its decisions, and nobody
/// else learns it.
/// </summary>
internal sealed class OutboundDecisionPersonalDataContributor : IPersonalDataContributor
{
    /// <summary>
    /// The record kind of a decision in an export.
    /// </summary>
    public const string DecisionKind = "OutboundDecision";

    private readonly ISession _session;
    private readonly IPhoneNumberService _phoneNumbers;
    private readonly IKeyedHasher _hasher;
    private readonly IReassignedNumberStore _reassignedNumbers;
    private readonly OutboundPreviews _previews;

    /// <summary>
    /// Initializes a new instance of the <see cref="OutboundDecisionPersonalDataContributor"/> class.
    /// </summary>
    /// <param name="session">The session.</param>
    /// <param name="phoneNumbers">Brings a number into the form it is stored in.</param>
    /// <param name="hasher">The hasher with the site's key.</param>
    /// <param name="reassignedNumbers">The answers about reassigned numbers.</param>
    /// <param name="previews">The checks of whole campaigns.</param>
    public OutboundDecisionPersonalDataContributor(
        ISession session,
        IPhoneNumberService phoneNumbers,
        IKeyedHasher hasher,
        IReassignedNumberStore reassignedNumbers,
        OutboundPreviews previews)
    {
        _session = session;
        _phoneNumbers = phoneNumbers;
        _hasher = hasher;
        _reassignedNumbers = reassignedNumbers;
        _previews = previews;
    }

    /// <inheritdoc/>
    public async Task ExportAsync(PersonalDataExportContext context, CancellationToken cancellationToken = default)
    {
        ArgumentNullException.ThrowIfNull(context);

        foreach (var record in await ListAsync(context.Subject, cancellationToken))
        {
            var exported = context.Add(DecisionKind, record.ItemId, $"{record.Request.Channel} ({record.Request.Purpose})", record.CreatedUtc);

            exported.Fields[nameof(record.Request.Destination)] = record.Request.Destination.Value;
            exported.Fields[nameof(record.Request.Channel)] = record.Request.Channel;
            exported.Fields[nameof(record.Request.Purpose)] = record.Request.Purpose;
            exported.Fields[nameof(record.Outcome)] = record.Outcome.ToString();
            exported.Fields[nameof(record.ReasonCode)] = record.ReasonCode;
            exported.Fields[nameof(record.DecidedUtc)] = ToText(record.DecidedUtc);
            exported.Fields[nameof(record.AttemptedUtc)] = record.AttemptedUtc is DateTime attemptedUtc ? ToText(attemptedUtc) : null;
        }
    }

    /// <inheritdoc/>
    public async Task AnonymizeAsync(PersonalDataAnonymizeContext context, CancellationToken cancellationToken = default)
    {
        ArgumentNullException.ThrowIfNull(context);

        var erased = 0;

        foreach (var record in await ListAsync(context.Subject, cancellationToken))
        {
            record.Erase(_hasher.Hash(OutboundRulesConstants.DestinationHashPurpose, record.Request.Destination.Value));
            await _session.SaveAsync(record, collection: OutboundRulesConstants.CollectionName, cancellationToken: cancellationToken);
            erased++;
        }

        var numbers = GetNumbers(context.Subject);

        foreach (var number in numbers)
        {
            await _reassignedNumbers.DeleteAsync(number, cancellationToken);
        }

        // What was written so far is kept first: the checks are on a session of their own, and SQLite has one writer.
        await _session.SaveChangesAsync(cancellationToken);
        await _previews.EraseAsync([.. numbers.Where(PhoneNumber.IsE164).Select(PhoneNumber.FromE164)], cancellationToken);

        context.Result.Count(DecisionKind, erased);
    }

    private async Task<IEnumerable<OutboundDecisionRecord>> ListAsync(PersonalDataSubject subject, CancellationToken cancellationToken)
    {
        var numbers = GetNumbers(subject);

        return numbers.Length == 0
            ? []
            : await _session
                .Query<OutboundDecisionRecord, OutboundDecisionIndex>(
                    index => index.Destination.IsIn(numbers),
                    collection: OutboundRulesConstants.CollectionName)
                .ListAsync(cancellationToken);
    }

    private string[] GetNumbers(PersonalDataSubject subject)
        => [.. subject.PhoneNumbers
            .SelectMany(number => new[] { number, _phoneNumbers.TryFormatToE164(number, regionCode: null, out var formatted) ? formatted : null })
            .Where(number => !string.IsNullOrEmpty(number))
            .Distinct(StringComparer.Ordinal)];

    private static string ToText(DateTime valueUtc)
        => DateTime.SpecifyKind(valueUtc, DateTimeKind.Utc).ToString("O", CultureInfo.InvariantCulture);
}
