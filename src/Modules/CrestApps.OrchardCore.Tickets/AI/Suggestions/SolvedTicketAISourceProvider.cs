using CrestApps.OrchardCore.Records;
using CrestApps.OrchardCore.Tickets.Core.AI;
using CrestApps.OrchardCore.Tickets.Models;
using CrestApps.OrchardCore.Tickets.Services;
using CrestApps.OrchardCore.Timeline.Models;
using CrestApps.OrchardCore.Timeline.Services;
using OrchardCore.ContentManagement;

namespace CrestApps.OrchardCore.Tickets.AI.Suggestions;

/// <summary>
/// Offers the solved tickets of the ticket's own account that the user may see, with the answer that solved each, as
/// sources of a suggestion. Another account's tickets are never offered, nor a ticket of a desk without an AI assistant.
/// </summary>
internal sealed class SolvedTicketAISourceProvider : ITicketAISourceProvider
{
    private const int Candidates = 50;

    private readonly ITicketService _tickets;
    private readonly ITicketAccessService _access;
    private readonly ITimelineService _timeline;
    private readonly ITicketAIModelProvider _models;

    public SolvedTicketAISourceProvider(ITicketService tickets, ITicketAccessService access, ITimelineService timeline, ITicketAIModelProvider models)
    {
        _tickets = tickets;
        _access = access;
        _timeline = timeline;
        _models = models;
    }

    public async Task<IReadOnlyList<TicketAISource>> FindAsync(TicketAISourceQuery query, CancellationToken cancellationToken = default)
    {
        ArgumentNullException.ThrowIfNull(query);

        var accountId = query.Ticket?.GetOrCreate<TicketPart>().AccountId;

        if (string.IsNullOrEmpty(accountId) || query.User is null)
        {
            return [];
        }

        var solved = new TicketQuery
        {
            AccountId = accountId,
            Categories = [TicketStatusCategory.Solved, TicketStatusCategory.Closed],
            Take = Candidates,
        };

        var scoped = await _access.ApplyScopeAsync(query.User, solved, cancellationToken);
        var (candidates, _) = await _tickets.ListAsync(scoped, cancellationToken);
        var sources = new List<TicketAISource>();

        foreach (var candidate in candidates
            .Where(candidate => candidate.ContentItemId != query.Ticket.ContentItemId)
            .Select(candidate => (Ticket: candidate, Score: TicketAIComposer.Relevance(query.Text, candidate.DisplayText)))
            .Where(pair => pair.Score > 0)
            .OrderByDescending(pair => pair.Score)
            .Take(Math.Clamp(query.Take, 1, 10)))
        {
            // Checked one by one: the list's scope is a query, the access service is the rule.
            if (!await _access.CanAsync(query.User, candidate.Ticket, TicketOperation.ViewAssigned, cancellationToken))
            {
                continue;
            }

            // Its desk keeps its tickets from every model, whichever desk asks.
            if (await _models.FindAsync(candidate.Ticket, cancellationToken) is null)
            {
                continue;
            }

            var page = await _timeline.ListAsync(new TimelineQuery
            {
                Subject = new RecordRef(TicketsConstants.RecordKind, candidate.Ticket.ContentItemId),
                Kinds = [TicketsConstants.EntryKinds.Reply],
                IncludeInternal = false,
                Take = 20,
            }, cancellationToken);

            var answer = page.Entries.Where(entry => entry.Visibility != TimelineVisibility.Internal && !string.IsNullOrWhiteSpace(entry.Body)).OrderByDescending(entry => entry.CreatedUtc).FirstOrDefault();
            var part = candidate.Ticket.GetOrCreate<TicketPart>();

            sources.Add(new TicketAISource
            {
                Record = new RecordRef(TicketsConstants.RecordKind, candidate.Ticket.ContentItemId),
                Id = string.IsNullOrEmpty(part.Number) ? candidate.Ticket.ContentItemId : part.Number,
                Kind = "SolvedTicket",
                AccountId = accountId,
                Visibility = TicketAISourceVisibility.Account,
                Title = candidate.Ticket.DisplayText,
                Text = answer?.Body?.Trim(),
            });
        }

        return sources;
    }
}
