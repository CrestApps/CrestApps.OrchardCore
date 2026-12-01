using CrestApps.OrchardCore.Core.Throttling;
using Microsoft.Extensions.DependencyInjection;
using OrchardCore.Modules;
using OrchardCore.RateLimits;

namespace CrestApps.OrchardCore.AI.A2A;

/// <summary>
/// Holds each caller of the A2A host to a number of requests a minute when Orchard Core's Rate Limits feature is
/// enabled.
/// </summary>
[Feature(A2AConstants.Feature.Host)]
[RequireFeatures(OrchardCoreFeatureIds.RateLimits)]
public sealed class A2AHostRateLimitsStartup : StartupBase
{
    public override void ConfigureServices(IServiceCollection services)
    {
        services.Configure<RateLimitsOptions>(options => options.AddClientGroupRateLimit(A2AHostStartup.RateLimitGroup, 60, TimeSpan.FromMinutes(1)));
    }
}
