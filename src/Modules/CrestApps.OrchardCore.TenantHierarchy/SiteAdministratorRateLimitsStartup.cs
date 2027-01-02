using CrestApps.OrchardCore.Core.Throttling;
using Microsoft.Extensions.DependencyInjection;
using OrchardCore.Modules;
using OrchardCore.RateLimits;

namespace CrestApps.OrchardCore.TenantHierarchy;

/// <summary>
/// Limits how often the page of an invited administrator can be called, when the Rate Limits feature is on.
/// </summary>
[Feature(TenantHierarchyConstants.Features.Child)]
[RequireFeatures(OrchardCoreFeatureIds.RateLimits)]
public sealed class SiteAdministratorRateLimitsStartup : StartupBase
{
    /// <inheritdoc/>
    public override void ConfigureServices(IServiceCollection services)
        => services.Configure<RateLimitsOptions>(options => options
            .AddClientGroupRateLimit(TenantHierarchyRateLimitGroups.SiteAdministrator, 30, TimeSpan.FromMinutes(1)));
}
