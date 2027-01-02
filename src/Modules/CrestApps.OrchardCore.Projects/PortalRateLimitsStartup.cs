using CrestApps.Core.Services;
using Microsoft.Extensions.DependencyInjection;
using OrchardCore.Modules;

namespace CrestApps.OrchardCore.Projects;

/// <summary>
/// Holds each signed-in customer to a number of change order decisions in the client portal, through Orchard Core's
/// Rate Limits, as the e-mailed approval decision page is held.
/// </summary>
[Feature(ProjectsConstants.Features.Portal)]
[RequireFeatures(OrchardCoreFeatureIds.RateLimits)]
public sealed class PortalRateLimitsStartup : StartupBase
{
    /// <inheritdoc />
    public override void ConfigureServices(IServiceCollection services)
        => services.Configure<global::OrchardCore.RateLimits.RateLimitsOptions>(options => options.AddGroupRateLimit(
            Controllers.ProjectPortalController.DecisionRateLimitGroup,
            global::OrchardCore.RateLimits.RateLimitPartitionHelpers.CreateFixedWindowPolicy(
                Controllers.ProjectPortalController.DecisionRateLimitGroup,
                Controllers.ProjectPortalController.DecisionsPerTenMinutes,
                TimeSpan.FromMinutes(10),
                global::OrchardCore.RateLimits.RateLimitPartitionHelpers.GetClientPartitionKey)));
}
