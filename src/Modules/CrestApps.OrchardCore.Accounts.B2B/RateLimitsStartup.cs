using CrestApps.OrchardCore.Core.Throttling;
using Microsoft.Extensions.DependencyInjection;
using OrchardCore.Modules;
using OrchardCore.RateLimits;

namespace CrestApps.OrchardCore.Accounts.B2B;

/// <summary>
/// The built-in limit of the OCI punchout start, listed read-only under Tools &gt; Rate Limits.
/// </summary>
[RequireFeatures(OrchardCoreFeatureIds.RateLimits)]
public sealed class RateLimitsStartup : StartupBase
{
    public override void ConfigureServices(IServiceCollection services)
        => services.Configure<RateLimitsOptions>(options => options
            .AddClientGroupRateLimit(B2BAccountsConstants.PunchoutRateLimitGroup, 10, TimeSpan.FromMinutes(1), networkOnly: true));
}
