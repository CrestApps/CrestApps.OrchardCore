using CrestApps.OrchardCore.Core.Throttling;
using Microsoft.Extensions.DependencyInjection;
using OrchardCore.Modules;
using OrchardCore.RateLimits;

namespace CrestApps.OrchardCore.Bookings;

/// <summary>
/// The built-in limit of joining a waitlist, listed read-only under Tools &gt; Rate Limits.
/// </summary>
[RequireFeatures(OrchardCoreFeatureIds.RateLimits)]
public sealed class RateLimitsStartup : StartupBase
{
    public override void ConfigureServices(IServiceCollection services)
        => services.Configure<RateLimitsOptions>(options => options
            .AddClientGroupRateLimit(BookingsConstants.WaitlistRateLimitGroup, 10, TimeSpan.FromMinutes(10), networkOnly: true));
}
