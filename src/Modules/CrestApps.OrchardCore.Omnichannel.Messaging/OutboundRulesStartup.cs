using CrestApps.OrchardCore.Omnichannel.Messaging.Drivers;
using CrestApps.OrchardCore.Omnichannel.Messaging.ViewModels;
using CrestApps.OrchardCore.OutboundRules;
using Microsoft.Extensions.DependencyInjection;
using OrchardCore.DisplayManagement.Handlers;
using OrchardCore.Modules;

namespace CrestApps.OrchardCore.Omnichannel.Messaging;

/// <summary>
/// Asks what a broadcast is for where the outbound rules are on, which they are with the text channel.
/// </summary>
[RequireFeatures(OutboundRulesConstants.FeatureId)]
public sealed class OutboundRulesStartup : StartupBase
{
    /// <inheritdoc/>
    public override void ConfigureServices(IServiceCollection services)
    {
        services.AddDisplayDriver<BroadcastCreateViewModel, BroadcastPurposeDisplayDriver>();
    }
}
