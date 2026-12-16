using CrestApps.OrchardCore.Core.Throttling;
using Microsoft.Extensions.DependencyInjection;
using OrchardCore.Modules;
using OrchardCore.RateLimits;

namespace CrestApps.OrchardCore.PointOfSale;

/// <summary>
/// The built-in limit of the till's payment, cash and return routes, listed read-only under Tools &gt; Rate Limits.
/// </summary>
[RequireFeatures(OrchardCoreFeatureIds.RateLimits)]
public sealed class RateLimitsStartup : StartupBase
{
    /// <inheritdoc/>
    public override void ConfigureServices(IServiceCollection services)
        => services.Configure<RateLimitsOptions>(options => options
            .AddClientGroupRateLimit(PosConstants.PaymentRateLimitGroup, 60, TimeSpan.FromMinutes(1))
            .AddJsonRejectionHandler("PayPosSale", "PosReturn", "MovePosShiftCash"));
}
