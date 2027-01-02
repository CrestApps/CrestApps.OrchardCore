using CrestApps.OrchardCore.Tickets.Core.Indexes;
using CrestApps.OrchardCore.Tickets.Models;
using CrestApps.OrchardCore.Tickets.Services;
using OrchardCore.ContentManagement;
using YesSql;
using YesSql.Services;

namespace CrestApps.OrchardCore.Tickets.Core.Services;

/// <summary>
/// Finishes what a request left: the open incidents of solved problems, beyond the ones solved with the problem.
/// </summary>
public sealed class TicketProblemCascade
{
    /// <summary>
    /// How many incidents one run solves at most.
    /// </summary>
    public const int PerRun = 200;

    private readonly ISession _session;
    private readonly ITicketService _tickets;
    private readonly TicketProblemObserver _observer;
    private readonly TicketLinkReader _links;

    /// <summary>
    /// Initializes a new instance of the <see cref="TicketProblemCascade"/> class.
    /// </summary>
    /// <param name="session">The session.</param>
    /// <param name="tickets">The ticket service.</param>
    /// <param name="observers">The ticket observers, one of which solves the incidents.</param>
    /// <param name="links">Reads the problems from the shared record links once the tickets' links were copied there, or
    /// <see langword="null"/> to read the tickets' own link index.</param>
    public TicketProblemCascade(ISession session, ITicketService tickets, IEnumerable<ITicketObserver> observers, TicketLinkReader links = null)
    {
        _session = session;
        _tickets = tickets;
        _observer = observers.OfType<TicketProblemObserver>().FirstOrDefault();
        _links = links;
    }

    /// <summary>
    /// Solves the open incidents of solved problems, up to <see cref="PerRun"/>.
    /// </summary>
    /// <param name="cancellationToken">A token to cancel the work.</param>
    /// <returns>How many were solved.</returns>
    public async Task<int> RunAsync(CancellationToken cancellationToken = default)
    {
        if (_observer is null)
        {
            return 0;
        }

        var problemIds = _links is not null
            ? [.. await _links.LinkedTicketIdsAsync(TicketLinkKinds.Problem, cancellationToken)]
            : (await _session.QueryIndex<TicketLinkIndex>(index => index.Kind == TicketLinkKinds.Problem).ListAsync(cancellationToken))
                .Select(index => index.LinkedTicketId)
                .Distinct(StringComparer.Ordinal)
                .ToArray();

        if (problemIds.Length == 0)
        {
            return 0;
        }

        var solvedProblems = await _session.QueryIndex<TicketIndex>(index => index.ContentItemId.IsIn(problemIds) && index.StatusCategory == TicketStatusCategory.Solved).ListAsync(cancellationToken);
        var solved = 0;

        foreach (var problem in solvedProblems)
        {
            if (solved >= PerRun)
            {
                break;
            }

            if (await _tickets.GetAsync(problem.ContentItemId) is not { } item)
            {
                continue;
            }

            solved += await _observer.SolveIncidentsAsync(item, item.GetOrCreate<TicketPart>().StatusId, by: null, PerRun - solved, cancellationToken);
        }

        return solved;
    }
}
