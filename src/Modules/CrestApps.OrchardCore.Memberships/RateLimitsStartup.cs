using CrestApps.OrchardCore.Core.Throttling;
using Microsoft.Extensions.DependencyInjection;
using OrchardCore.Modules;
using OrchardCore.RateLimits;

namespace CrestApps.OrchardCore.Memberships;

/// <summary>
/// The built-in limit of adding and removing the people a membership covers, listed read-only under Tools &gt; Rate
/// Limits.
/// </summary>
[RequireFeatures(OrchardCoreFeatureIds.RateLimits)]
public sealed class RateLimitsStartup : StartupBase
{
    public override void ConfigureServices(IServiceCollection services)
        => services.Configure<RateLimitsOptions>(options => options
            .AddClientGroupRateLimit(MembershipsConstants.PeopleRateLimitGroup, 30, TimeSpan.FromMinutes(1)));
}
