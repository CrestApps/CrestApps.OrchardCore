using CrestApps.OrchardCore.Core;
using Microsoft.Extensions.DependencyInjection;
using OrchardCore.Modules;

namespace CrestApps.OrchardCore.OutboundRules;

/// <summary>
/// Says what Orchard Core's notifications by text are for.
/// </summary>
[RequireFeatures(OrchardCoreFeatureIds.Sms, OrchardCoreFeatureIds.Notifications)]
public sealed class OrchardSmsNotificationsStartup : StartupBase
{
    /// <inheritdoc/>
    public override int Order => ServiceDecorators.Order;

    /// <inheritdoc/>
    public override void ConfigureServices(IServiceCollection services)
        => services.AddOutboundSmsNotificationPurpose();
}
