using CrestApps.Core.Services;
using Microsoft.Extensions.DependencyInjection;
using OrchardCore.Modules;
using OrchardCore.RateLimits;

namespace CrestApps.OrchardCore.Approvals;

/// <summary>
/// Holds each visitor address to a number of e-mailed decision pages (behind a proxy, set up Reverse Proxy so it is the
/// visitor's address, not the proxy's). The feature depends on Rate Limits, so the limit always applies.
/// </summary>
[RequireFeatures(OrchardCoreFeatureIds.RateLimits)]
public sealed class RateLimitsStartup : StartupBase
{
    /// <inheritdoc />
    public override void ConfigureServices(IServiceCollection services)
        => services.Configure<RateLimitsOptions>(options => options.AddGroupRateLimit(
            Controllers.ApprovalDecisionLinkController.RateLimitGroup,
            RateLimitPartitionHelpers.CreateFixedWindowPerIpPolicy(Controllers.ApprovalDecisionLinkController.RateLimitGroup, Controllers.ApprovalDecisionLinkController.RequestsPerTenMinutes, TimeSpan.FromMinutes(10))));
}
