using CrestApps.OrchardCore.Records;
using CrestApps.OrchardCore.Tickets.Core.AI;
using CrestApps.OrchardCore.Tickets.Services;
using CrestApps.OrchardCore.TimeTracker.Services;

namespace CrestApps.OrchardCore.Tickets.AI.Suggestions;

/// <summary>
/// Keeps what a person wrote on a ticket out of their AI time suggestions when the ticket's desk has no AI assistant.
/// </summary>
internal sealed class TicketTimeActivityTextRule : ITimeActivityTextRule
{
    private readonly ITicketService _tickets;
    private readonly ITicketAIModelProvider _models;

    public TicketTimeActivityTextRule(ITicketService tickets, ITicketAIModelProvider models)
    {
        _tickets = tickets;
        _models = models;
    }

    public async Task<bool> MayReadAsync(RecordRef subject, CancellationToken cancellationToken = default)
        => !string.Equals(subject.Kind, TicketsConstants.RecordKind, StringComparison.Ordinal)
            || await _tickets.GetAsync(subject.Id) is { } ticket && await _models.FindAsync(ticket, cancellationToken) is not null;
}
