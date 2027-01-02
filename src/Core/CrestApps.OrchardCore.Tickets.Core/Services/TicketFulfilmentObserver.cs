using CrestApps.OrchardCore.Tickets.Models;
using CrestApps.OrchardCore.Tickets.Services;
using Microsoft.Extensions.DependencyInjection;
using OrchardCore.ContentManagement;
using OrchardCore.Environment.Shell.Scope;

namespace CrestApps.OrchardCore.Tickets.Core.Services;

/// <summary>
/// Fulfils requests of service catalog categories: a new request once its work is committed (so an approval another
/// observer started is seen), and an approved one when its approval is decided.
/// </summary>
public sealed class TicketFulfilmentObserver : ITicketObserver
{
    private readonly IServiceProvider _services;

    /// <summary>
    /// Initializes a new instance of the <see cref="TicketFulfilmentObserver"/> class.
    /// </summary>
    /// <param name="services">The services; the fulfilment is resolved when used, as it uses the ticket service that runs
    /// the observers.</param>
    public TicketFulfilmentObserver(IServiceProvider services)
    {
        _services = services;
    }

    /// <inheritdoc/>
    public Task CreatedAsync(ContentItem ticket, CancellationToken cancellationToken = default)
    {
        var ticketId = ticket.ContentItemId;

        if (ShellScope.Current is not null)
        {
            ShellScope.AddDeferredTask(scope => scope.ServiceProvider.GetRequiredService<TicketFulfilment>().FulfilWhenReadyAsync(ticketId));

            return Task.CompletedTask;
        }

        return _services.GetRequiredService<TicketFulfilment>().FulfilWhenReadyAsync(ticketId, cancellationToken);
    }

    /// <inheritdoc/>
    public Task ApprovalDecidedAsync(ContentItem ticket, TicketApprovalState state, CancellationToken cancellationToken = default)
        => state == TicketApprovalState.Approved
            ? _services.GetRequiredService<TicketFulfilment>().FulfilWhenReadyAsync(ticket.ContentItemId, cancellationToken)
            : Task.CompletedTask;
}
