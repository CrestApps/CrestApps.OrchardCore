using System.Globalization;
using CrestApps.OrchardCore.FollowUps.Core.Indexes;
using CrestApps.OrchardCore.FollowUps.Models;
using CrestApps.OrchardCore.Parties.Models;
using CrestApps.OrchardCore.Parties.Services;
using CrestApps.OrchardCore.PersonalData;
using Microsoft.Extensions.Localization;
using YesSql;
using YesSql.Services;

namespace CrestApps.OrchardCore.FollowUps.Core.Services;

/// <summary>
/// The follow-ups a person receives, in a personal data request: found by their recipient, which is the person's account, a
/// party the account is (their customer or staff record), a record the request names (<see cref="PersonalDataSubject.Parties"/>),
/// or a party of any kind but an account that has one of their e-mail addresses. An export lists each with its values, reasons and step notes. An erasure cancels an open one, so nothing more is
/// sent, and removes the recipient, the values, the reasons and the notes; the record, the steps and their times stay.
/// </summary>
internal sealed class FollowUpPersonalDataContributor : IPersonalDataContributor
{
    public const string RecordKind = "FollowUp";

    // How many recipients, and how many follow-ups, are read at a time.
    private const int BatchSize = 200;

    private readonly ISession _session;
    private readonly FollowUpRequestedChanges _changes;
    private readonly IPartyDirectory _parties;
    private readonly IPartyMembershipService _membership;
    private readonly IEnumerable<IUserPartySource> _userParties;

    internal readonly IStringLocalizer S;

    public FollowUpPersonalDataContributor(
        ISession session,
        FollowUpRequestedChanges changes,
        IPartyDirectory parties,
        IPartyMembershipService membership,
        IEnumerable<IUserPartySource> userParties,
        IStringLocalizer<FollowUpPersonalDataContributor> stringLocalizer)
    {
        _session = session;
        _changes = changes;
        _parties = parties;
        _membership = membership;
        _userParties = userParties;
        S = stringLocalizer;
    }

    // Before the contributors that erase the e-mail address of the customer or contact a follow-up is for.
    public int Order => -200;

    public async Task ExportAsync(PersonalDataExportContext context, CancellationToken cancellationToken = default)
    {
        ArgumentNullException.ThrowIfNull(context);

        foreach (var followUp in await ListAsync(context.Subject, cancellationToken))
        {
            var record = context.Add(RecordKind, followUp.ItemId, followUp.Kind, followUp.CreatedUtc);

            record.Fields[nameof(FollowUp.Subject)] = followUp.Subject.ToString();
            record.Fields[nameof(FollowUp.Recipient)] = followUp.Recipient.ToString();
            record.Fields[nameof(FollowUp.State)] = followUp.State.ToString();
            record.Fields[nameof(FollowUp.StateReason)] = followUp.StateReason;
            record.Fields[nameof(FollowUp.AnchorUtc)] = Text(followUp.AnchorUtc);

            foreach (var (name, value) in followUp.Data)
            {
                record.Fields[$"{nameof(FollowUp.Data)}.{name}"] = value;
            }

            foreach (var step in followUp.Steps)
            {
                var prefix = $"Step{step.Number.ToString(CultureInfo.InvariantCulture)}.";

                record.Fields[prefix + nameof(FollowUpStep.Status)] = step.Status.ToString();
                record.Fields[prefix + nameof(FollowUpStep.DueUtc)] = Text(step.DueUtc);
                record.Fields[prefix + nameof(FollowUpStep.CompletedUtc)] = step.CompletedUtc is { } completedUtc ? Text(completedUtc) : null;
                record.Fields[prefix + nameof(FollowUpStep.Note)] = step.Note;
            }
        }
    }

    public async Task AnonymizeAsync(PersonalDataAnonymizeContext context, CancellationToken cancellationToken = default)
    {
        ArgumentNullException.ThrowIfNull(context);

        foreach (var followUp in await ListAsync(context.Subject, cancellationToken))
        {
            // Asked for in this unit of work and applied right after it, since the queue may be saving the follow-up now.
            await _changes.RequestErasureAsync(followUp, S["The recipient's personal data was erased."], cancellationToken);

            context.Result.Count(RecordKind);
        }
    }

    private async Task<List<FollowUp>> ListAsync(PersonalDataSubject subject, CancellationToken cancellationToken)
    {
        var followUps = new List<FollowUp>();

        foreach (var recipients in (await ListRecipientsAsync(subject, cancellationToken)).Chunk(BatchSize))
        {
            for (var skip = 0; ; skip += BatchSize)
            {
                var page = (await _session.Query<FollowUp, FollowUpIndex>(index => index.Recipient.IsIn(recipients), collection: FollowUpsConstants.CollectionName)
                    .OrderBy(index => index.Id)
                    .Skip(skip)
                    .Take(BatchSize)
                    .ListAsync(cancellationToken)).ToList();

                followUps.AddRange(page);

                if (page.Count < BatchSize)
                {
                    break;
                }
            }
        }

        return followUps;
    }

    // Not the accounts the person is a member of, or whose address they share: what is sent to those is the organization's.
    private async Task<HashSet<string>> ListRecipientsAsync(PersonalDataSubject subject, CancellationToken cancellationToken)
    {
        var parties = new HashSet<PartyRef>(subject.Parties);

        foreach (var userId in subject.UserIds)
        {
            parties.UnionWith(await UserParties.GetAsync(_userParties, userId, cancellationToken));
            parties.UnionWith((await _membership.GetPartiesAsync(userId, cancellationToken)).Where(party => string.Equals(party.Kind, PartyKinds.Customer, StringComparison.Ordinal)));
        }

        foreach (var kind in _parties.Kinds.Where(kind => !string.Equals(kind, PartyKinds.Account, StringComparison.OrdinalIgnoreCase)))
        {
            foreach (var email in subject.Emails)
            {
                parties.UnionWith((await _parties.GetSource(kind).FindIdsByEmailAsync(email, cancellationToken)).Select(id => new PartyRef(kind, id)));
            }
        }

        return [.. parties.Where(party => !party.IsEmpty).Select(party => FollowUpRecipients.Normalize(_parties, party).ToString())];
    }

    private static string Text(DateTime utc)
        => utc.ToString("O", CultureInfo.InvariantCulture);
}
