using CrestApps.OrchardCore.Agreements.Models;
using CrestApps.OrchardCore.Agreements.Services;
using CrestApps.OrchardCore.Tickets.Core.Indexes;
using YesSql;
using ISession = YesSql.ISession;

namespace CrestApps.OrchardCore.Tickets.Agreements;

/// <summary>
/// Reports the incidents of agreements that count them (plan M09 C; WP06-T06): one incident per ticket solved under the
/// agreement, counted when it was first solved. Agreements without an Incidents entitlement get nothing.
/// </summary>
internal sealed class TicketIncidentUsageProvider : IAgreementUsageProvider
{
    private readonly ISession _session;

    public TicketIncidentUsageProvider(ISession session)
    {
        _session = session;
    }

    public string Name => "TicketIncidents";

    public async Task<IReadOnlyList<AgreementUsage>> ListAsync(Agreement agreement, DateTime fromUtc, DateTime toUtc, CancellationToken cancellationToken = default)
    {
        ArgumentNullException.ThrowIfNull(agreement);

        if (agreement.Entitlements?.Any(entitlement => entitlement.Kind == EntitlementKind.Incidents) != true)
        {
            return [];
        }

        var agreementId = agreement.ItemId;
        var tickets = await _session.QueryIndex<TicketIndex>(index => index.AgreementId == agreementId && index.SolvedUtc >= fromUtc && index.SolvedUtc < toUtc)
            .ListAsync(cancellationToken);

        return [.. tickets
            .Where(ticket => ticket.SolvedUtc is not null)
            .OrderBy(ticket => ticket.SolvedUtc)
            .Select(ticket => new AgreementUsage
            {
                Source = Name,
                SourceRef = TicketsConstants.RecordKind + ":" + ticket.ContentItemId,
                Description = ticket.Number,
                StartUtc = ticket.SolvedUtc.Value,
                Unit = AgreementUsageUnit.Incidents,
                Quantity = 1,
            })];
    }
}
