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
        var tickets = await _session.QueryIndex<TicketIndex>(index => index.AgreementId.IsIn(ids) && index.SolvedUtc >= fromUtc && index.SolvedUtc < toUtc)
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
