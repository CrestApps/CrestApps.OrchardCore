using CrestApps.OrchardCore.Core.Throttling;
using CrestApps.OrchardCore.Customers.Services;
using Microsoft.Extensions.DependencyInjection;
using OrchardCore.Modules;
using OrchardCore.RateLimits;

namespace CrestApps.OrchardCore.Customers;

/// <summary>
/// The built-in limit of the guest-order claim link's posts, listed read-only under Tools &gt; Rate Limits. The attempt
/// policies of <see cref="GuestOrderClaims"/> limit the links each user asks for on top of it.
/// </summary>
[RequireFeatures(OrchardCoreFeatureIds.RateLimits)]
public sealed class GuestOrderClaimRateLimitsStartup : StartupBase
{
    public override void ConfigureServices(IServiceCollection services)
        => services.Configure<RateLimitsOptions>(options => options
            .AddClientGroupRateLimit(GuestOrderClaimConstants.RateLimitGroup, 20, TimeSpan.FromMinutes(10)));
}
