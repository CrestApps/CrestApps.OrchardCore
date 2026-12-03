using CrestApps.OrchardCore.AI.Core;
using CrestApps.OrchardCore.AI.Core.ApiKeys;
using CrestApps.OrchardCore.Core.Throttling;
using Microsoft.Extensions.DependencyInjection;
using OrchardCore.Modules;
using OrchardCore.RateLimits;

namespace CrestApps.OrchardCore.AI;

/// <summary>
/// Holds each caller of the completion API to a burst limit when Orchard Core's Rate Limits feature is enabled, on top of
/// the quota per API key.
/// </summary>
[Feature(AIConstants.Feature.ChatApi)]
[RequireFeatures(OrchardCoreFeatureIds.RateLimits)]
public sealed class ApiChatRateLimitsStartup : StartupBase
{
    public override void ConfigureServices(IServiceCollection services)
    {
        services.Configure<RateLimitsOptions>(options => options
            .AddClientGroupRateLimit(AICompletionQuotaFilter.RateLimitGroup, 60, TimeSpan.FromMinutes(1))
            .AddJsonRejectionHandler("CompleteAIChat", "CompleteAIUtility"));
    }
}
