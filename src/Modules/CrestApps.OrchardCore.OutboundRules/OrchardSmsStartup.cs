using CrestApps.OrchardCore.Core;
using CrestApps.OrchardCore.OutboundRules.Core.Texts;
using Microsoft.AspNetCore.Builder;
using Microsoft.AspNetCore.Routing;
using Microsoft.Extensions.DependencyInjection;
using OrchardCore.Modules;

namespace CrestApps.OrchardCore.OutboundRules;

/// <summary>
/// Puts the gate in front of Orchard Core's SMS service, whoever calls it. It runs after the startups that register what
/// it wraps.
/// </summary>
[RequireFeatures(OrchardCoreFeatureIds.Sms)]
public sealed class OrchardSmsStartup : StartupBase
{
    /// <inheritdoc/>
    public override int Order => ServiceDecorators.Order;

    /// <inheritdoc/>
    public override void ConfigureServices(IServiceCollection services)
        => services.AddOutboundSmsGuard();

    /// <inheritdoc/>
    public override void Configure(IApplicationBuilder app, IEndpointRouteBuilder routes, IServiceProvider serviceProvider)
        => app.UseMiddleware<OrchardTextPurposeMiddleware>();
}
