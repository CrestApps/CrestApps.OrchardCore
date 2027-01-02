using Microsoft.Extensions.DependencyInjection;
using OrchardCore.ContentManagement;
using OrchardCore.Modules;
using OrchardCore.RateLimits;

namespace CrestApps.OrchardCore.ProfessionalServices.Portal;

/// <summary>
/// Holds portal administrators to a number of approval decisions, when Orchard Core's Rate Limits feature is on.
/// </summary>
[RequireFeatures(OrchardCoreFeatureIds.RateLimits)]
public sealed class RateLimitsStartup : StartupBase
{
    /// <summary>
    /// Decisions a portal user may post in ten minutes.
    /// </summary>
    public const int DecisionsPerTenMinutes = 60;

    /// <inheritdoc/>
    public override void ConfigureServices(IServiceCollection services)
        => services.Configure<RateLimitsOptions>(options => options.AddGroupRateLimit(
            ProfessionalServicesPortalConstants.RateLimitGroup,
            RateLimitPartitionHelpers.CreateFixedWindowPolicy(ProfessionalServicesPortalConstants.RateLimitGroup, DecisionsPerTenMinutes, TimeSpan.FromMinutes(10), RateLimitPartitionHelpers.GetClientPartitionKey)));
}
