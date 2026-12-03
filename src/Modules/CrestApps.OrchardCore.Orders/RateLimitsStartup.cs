using CrestApps.OrchardCore.Core.Throttling;
using CrestApps.OrchardCore.Orders.Api;
using CrestApps.OrchardCore.Orders.Core;
using Microsoft.Extensions.DependencyInjection;
using OrchardCore.Modules;
using OrchardCore.RateLimits;

namespace CrestApps.OrchardCore.Orders;

/// <summary>
/// The built-in limits of the order lookup and of refunding and canceling an order over the API, listed read-only under
/// Tools &gt; Rate Limits.
/// </summary>
[RequireFeatures(OrchardCoreFeatureIds.RateLimits)]
public sealed class RateLimitsStartup : StartupBase
{
    /// <inheritdoc/>
    public override void ConfigureServices(IServiceCollection services)
        => services.Configure<RateLimitsOptions>(options => options
            .AddClientGroupRateLimit(OrderConstants.FindRateLimitGroup, 10, TimeSpan.FromMinutes(10), networkOnly: true)
            .AddClientGroupRateLimit(OrderAdminApiEndpoints.MoneyRateLimitGroup, 30, TimeSpan.FromMinutes(1))
            .AddJsonRejectionHandler("RefundOrder", "CancelOrder"));
}
