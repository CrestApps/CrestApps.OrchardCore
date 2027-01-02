using CrestApps.OrchardCore.ServiceLevels.Models;
using CrestApps.OrchardCore.ServiceLevels.Services;
using CrestApps.OrchardCore.Tickets.Services;

namespace CrestApps.OrchardCore.Tickets.Core.Services;

/// <summary>
/// Runs the escalation chains when a ticket's service-level target is close or missed. The service-level monitor tells it
/// once per timer; the escalation service keeps each step to once per timer too.
/// </summary>
public sealed class TicketEscalationServiceLevelObserver : IServiceLevelObserver
{
    private readonly Lazy<ITicketEscalationService> _escalations;

    /// <summary>
    /// Initializes a new instance of the <see cref="TicketEscalationServiceLevelObserver"/> class.
    /// </summary>
    /// <param name="escalations">The ticket escalation service, resolved when used.</param>
    public TicketEscalationServiceLevelObserver(Lazy<ITicketEscalationService> escalations)
    {
        _escalations = escalations;
    }

    /// <inheritdoc/>
    public Task WarningAsync(ServiceLevelTimer timer, CancellationToken cancellationToken = default)
        => RunAsync(timer, breached: false, cancellationToken);

    /// <inheritdoc/>
    public Task BreachedAsync(ServiceLevelTimer timer, CancellationToken cancellationToken = default)
        => RunAsync(timer, breached: true, cancellationToken);

    private Task RunAsync(ServiceLevelTimer timer, bool breached, CancellationToken cancellationToken)
        => string.Equals(timer?.Subject.Kind, TicketsConstants.RecordKind, StringComparison.Ordinal)
            ? _escalations.Value.RunAsync(timer.Subject.Id, timer.ItemId, timer.Metric, breached, cancellationToken)
            : Task.CompletedTask;
}
