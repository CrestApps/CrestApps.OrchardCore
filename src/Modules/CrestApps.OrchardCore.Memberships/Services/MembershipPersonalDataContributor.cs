using System.Globalization;
using CrestApps.OrchardCore.Customers.PersonalData;
using CrestApps.OrchardCore.Memberships.Models;
using CrestApps.OrchardCore.Parties.Models;

namespace CrestApps.OrchardCore.Memberships.Services;

/// <summary>
/// Exports a member's memberships, found by their account, with the people each covers and their check-ins, and the
/// memberships the person is one of the people of; anonymizes the names each one copied. The membership itself stays,
/// because it records what was bought and the roles it gave.
/// </summary>
public sealed class MembershipPersonalDataContributor : ICommercePersonalDataContributor
{
    /// <summary>
    /// The kind of record memberships are exported as.
    /// </summary>
    public const string RecordKind = "Membership";

    /// <summary>
    /// The kind of record check-ins are exported as.
    /// </summary>
    public const string VisitKind = "MembershipVisit";

    /// <summary>
    /// The most check-ins exported for one membership.
    /// </summary>
    internal const int MaxVisits = 1000;

    /// <inheritdoc/>
    /// <remarks>
    /// The guest retention expiry never reached these records, so only an explicit erasure request does.
    /// </remarks>
    public bool TakesPartInRetentionExpiry => false;

    private readonly IMembershipStore _memberships;
    private readonly IMembershipVisitStore _visits;

    /// <summary>
    /// Initializes a new instance of the <see cref="MembershipPersonalDataContributor"/> class.
    /// </summary>
    /// <param name="memberships">The store of memberships.</param>
    /// <param name="visits">The store of check-ins.</param>
    public MembershipPersonalDataContributor(IMembershipStore memberships, IMembershipVisitStore visits = null)
    {
        _memberships = memberships;
        _visits = visits;
    }

    /// <inheritdoc/>
    public Task IdentifyAsync(CommercePersonalDataSubject subject, CancellationToken cancellationToken = default)
        => Task.CompletedTask;

    /// <inheritdoc/>
    public async Task ExportAsync(CommercePersonalDataExportContext context, CancellationToken cancellationToken = default)
    {
        ArgumentNullException.ThrowIfNull(context);

        foreach (var membership in await FindAsync(context.Subject, cancellationToken))
        {
            // The buyer gets the whole membership; a person it covers gets only their own entry and check-ins.
            var isBuyer = context.Subject.UserIds.Contains(membership.UserId);
            var own = isBuyer
                ? membership.Members ?? []
                : (membership.Members ?? []).Where(member => IsSubject(member, context.Subject)).ToList();
            var cards = new HashSet<string>(own.Select(member => member.CardNumber).Where(card => !string.IsNullOrEmpty(card)), StringComparer.Ordinal);

            if (isBuyer && !string.IsNullOrEmpty(membership.CardNumber))
            {
                cards.Add(membership.CardNumber);
            }

            context.Export.Records.Add(new CommercePersonalDataRecord
            {
                Kind = RecordKind,
                Id = membership.ItemId,
                CreatedUtc = membership.CreatedUtc,
                Values =
                {
                    [nameof(Membership.Title)] = membership.Title,
                    [nameof(Membership.UserName)] = isBuyer ? membership.UserName : null,
                    [nameof(Membership.Status)] = membership.Status.ToString(),
                    [nameof(Membership.StartsUtc)] = membership.StartsUtc.ToString("O", CultureInfo.InvariantCulture),
                    [nameof(Membership.EndsUtc)] = membership.EndsUtc?.ToString("O", CultureInfo.InvariantCulture),
                    [nameof(Membership.RoleNames)] = string.Join(", ", membership.RoleNames ?? []),
                    [nameof(Membership.CardNumber)] = string.Join(", ", cards),
                    [nameof(Membership.VisitsLeft)] = membership.VisitsLeft?.ToString(CultureInfo.InvariantCulture),
                    [nameof(Membership.Members)] = string.Join(", ", own.Select(member => member.Name)),
                },
            });

            if (_visits is null)
            {
                continue;
            }

            foreach (var visit in await _visits.ListByMembershipAsync(membership.ItemId, MaxVisits, cancellationToken) ?? [])
            {
                if (!isBuyer && (visit.CardNumber is null || !cards.Contains(visit.CardNumber)))
                {
                    continue;
                }

                context.Export.Records.Add(new CommercePersonalDataRecord
                {
                    Kind = VisitKind,
                    Id = visit.ItemId,
                    CreatedUtc = visit.CheckedInUtc,
                    Values =
                    {
                        [nameof(MembershipVisit.MembershipId)] = visit.MembershipId,
                        [nameof(MembershipVisit.Name)] = visit.Name,
                        [nameof(MembershipVisit.Title)] = visit.Title,
                        [nameof(MembershipVisit.CheckedInUtc)] = visit.CheckedInUtc.ToString("O", CultureInfo.InvariantCulture),
                    },
                });
            }
        }
    }

    /// <inheritdoc/>
    public async Task AnonymizeAsync(CommercePersonalDataAnonymizeContext context, CancellationToken cancellationToken = default)
    {
        ArgumentNullException.ThrowIfNull(context);

        foreach (var membership in await FindAsync(context.Subject, cancellationToken))
        {
            var isBuyer = context.Subject.UserIds.Contains(membership.UserId);
            var names = new HashSet<string>(StringComparer.Ordinal);

            if (isBuyer)
            {
                // The buyer's own data: their name, and the names of the people they added.
                names.Add(membership.UserName ?? string.Empty);
                membership.UserName = context.ReplaceName(membership.UserName);
                membership.EndedReason = context.Scrub(membership.EndedReason);
            }

            foreach (var member in membership.Members ?? [])
            {
                if (isBuyer || IsSubject(member, context.Subject))
                {
                    names.Add(member.Name ?? string.Empty);
                    member.Name = context.ReplaceName(member.Name);
                }
            }

            await _memberships.UpdateAsync(membership, cancellationToken);
            context.Result.Count(RecordKind);

            if (_visits is null)
            {
                continue;
            }

            foreach (var visit in await _visits.ListByMembershipAsync(membership.ItemId, MaxVisits, cancellationToken) ?? [])
            {
                if (visit.Name is not null && names.Contains(visit.Name))
                {
                    visit.Name = context.ReplaceName(visit.Name);

                    await _visits.UpdateAsync(visit, cancellationToken);
                    context.Result.Count(VisitKind);
                }
            }
        }
    }

    private static bool IsSubject(MembershipMember member, CommercePersonalDataSubject subject)
        => member.Party.Kind == PartyKinds.User && subject.UserIds.Contains(member.Party.Id);

    private async Task<IReadOnlyList<Membership>> FindAsync(CommercePersonalDataSubject subject, CancellationToken cancellationToken)
    {
        var found = new Dictionary<string, Membership>(StringComparer.Ordinal);

        foreach (var userId in subject.UserIds)
        {
            foreach (var membership in await _memberships.ListByUserAsync(userId, cancellationToken) ?? [])
            {
                found[membership.ItemId] = membership;
            }

            foreach (var membership in await _memberships.ListByPersonAsync(userId, cancellationToken) ?? [])
            {
                found.TryAdd(membership.ItemId, membership);
            }
        }

        return [.. found.Values];
    }
}
