using CrestApps.OrchardCore.ServiceLevels.Models;
using CrestApps.OrchardCore.ServiceLevels.Services;
using CrestApps.OrchardCore.Tickets.Services;
using Microsoft.Extensions.DependencyInjection;

namespace CrestApps.OrchardCore.Tickets.Core.Services;

/// <summary>
/// Runs the escalation chains when a ticket's service-level target is close or missed. The service-level monitor tells it
/// once per timer; the escalation service keeps each step to once per timer too.
/// </summary>
public sealed class TicketEscalationServiceLevelObserver : IServiceLevelObserver
{
    private readonly IServiceProvider _services;

    /// <summary>
    /// Initializes a new instance of the <see cref="TicketEscalationServiceLevelObserver"/> class.
    /// </summary>
    /// <param name="services">The services; the escalation service is resolved when used, as it reaches the ticket service
    /// whose tracker constructs this observer.</param>
    public TicketEscalationServiceLevelObserver(IServiceProvider services)
    {
        _services = services;
    }

    /// <inheritdoc/>
    public Task WarningAsync(ServiceLevelTimer timer, CancellationToken cancellationToken = default)
        => RunAsync(timer, breached: false, cancellationToken);

    /// <inheritdoc/>
    public Task BreachedAsync(ServiceLevelTimer timer, CancellationToken cancellationToken = default)
        => RunAsync(timer, breached: true, cancellationToken);

    private Task RunAsync(ServiceLevelTimer timer, bool breached, CancellationToken cancellationToken)
        => string.Equals(timer?.Subject.Kind, TicketsConstants.RecordKind, StringComparison.Ordinal)
            ? _services.GetRequiredService<ITicketEscalationService>().RunAsync(timer.Subject.Id, timer.ItemId, timer.Metric, breached, cancellationToken)
            : Task.CompletedTask;
}
