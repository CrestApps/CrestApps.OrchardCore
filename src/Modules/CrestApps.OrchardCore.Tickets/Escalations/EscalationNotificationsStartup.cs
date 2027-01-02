using CrestApps.Core.Services;
using CrestApps.OrchardCore.Tickets.Notifications;
using CrestApps.OrchardCore.Tickets.Services;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.DependencyInjection.Extensions;
using OrchardCore.Modules;
using ISession = YesSql.ISession;

namespace CrestApps.OrchardCore.Tickets.Escalations;

/// <summary>
/// Tells the people an escalation step names through Orchard's notifications.
/// </summary>
[RequireFeatures(OrchardCoreFeatureIds.Notifications)]
public sealed class EscalationNotificationsStartup : StartupBase
{
    /// <inheritdoc/>
    public override void ConfigureServices(IServiceCollection services)
    {
        services.TryAddScoped<TicketNotificationSender>();
        services.TryAddScoped<ITicketEscalationNotifier, TicketEscalationNotifier>();
    }
}
