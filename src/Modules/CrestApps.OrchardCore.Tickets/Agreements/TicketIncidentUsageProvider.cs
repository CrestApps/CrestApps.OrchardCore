using CrestApps.OrchardCore.Agreements.Models;
using CrestApps.OrchardCore.Agreements.Services;
using CrestApps.OrchardCore.Tickets.Core.Indexes;
using YesSql;
using YesSql.Services;
using ISession = YesSql.ISession;

namespace CrestApps.OrchardCore.Tickets.Agreements;

/// <summary>
/// Reports the incidents of agreements that count them (plan M09 C; WP06-T06): one incident per ticket solved under the
/// agreement, counted when it was first solved. Agreements without an Incidents entitlement get nothing.
/// </summary>
internal sealed class TicketIncidentUsageProvider : IAgreementUsageProvider
{
    private readonly ISession _session;
    private readonly IAgreementVersionService _versions;

    public TicketIncidentUsageProvider(ISession session, IAgreementVersionService versions)
    {
        _session = session;
        _versions = versions;
    }

    public string Name => "TicketIncidents";

    public async Task<IReadOnlyList<AgreementUsage>> ListAsync(Agreement agreement, DateTime fromUtc, DateTime toUtc, CancellationToken cancellationToken = default)
    {
        ArgumentNullException.ThrowIfNull(agreement);

        if (agreement.Entitlements?.Any(entitlement => entitlement.Kind == EntitlementKind.Incidents) != true)
        {
            return [];
        }

        // A ticket opened under an earlier version and solved under this one counts here.
        var ids = await _versions.ListIdsAsync(agreement, cancellationToken);
        var tickets = await _session.QueryIndex<TicketIndex>(index => index.AgreementId.IsIn(ids)
                && ((index.FirstSolvedUtc >= fromUtc && index.FirstSolvedUtc < toUtc)
                    || (index.FirstSolvedUtc == null && index.SolvedUtc >= fromUtc && index.SolvedUtc < toUtc)))
            .ListAsync(cancellationToken);

        // A ticket indexed before its first solution was kept has only the last one.
        return [.. tickets
            .OrderBy(ticket => ticket.FirstSolvedUtc ?? ticket.SolvedUtc)
            .Select(ticket => new AgreementUsage
            {
                Source = Name,
                EntryId = ticket.ContentItemId,
                SourceRef = TicketsConstants.RecordKind + ":" + ticket.ContentItemId,
                Description = ticket.Number,
                StartUtc = (ticket.FirstSolvedUtc ?? ticket.SolvedUtc).Value,
                Unit = AgreementUsageUnit.Incidents,
                Quantity = 1,
            })];
    }
}
