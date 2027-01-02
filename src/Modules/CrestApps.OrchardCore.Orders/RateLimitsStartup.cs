using CrestApps.OrchardCore.Core.Throttling;
using CrestApps.OrchardCore.Orders.Api;
using CrestApps.OrchardCore.Orders.Controllers;
using CrestApps.OrchardCore.Orders.Core;
using Microsoft.AspNetCore.Http;
using Microsoft.AspNetCore.Mvc.Controllers;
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
            .AddShopperGroupRateLimit(OrderConstants.FindRateLimitGroup, 10, 240, TimeSpan.FromMinutes(10), GetFindKey)
            .AddClientGroupRateLimit(OrderAdminApiEndpoints.MoneyRateLimitGroup, 30, TimeSpan.FromMinutes(1))
            .AddJsonRejectionHandler("RefundOrder", "CancelOrder"));

    // Making an account from an order is in the lookups' group. On a network every visitor may share, all of them made ten
    // accounts in ten minutes at most, lookups included, so there it counts by itself against the higher limit.
    private static string GetFindKey(HttpContext httpContext)
        => httpContext.GetEndpoint()?.Metadata.GetMetadata<ControllerActionDescriptor>()?.ControllerTypeInfo == typeof(OrderAccountController)
            ? ClientNetworkKey.ForShopperOrSharedNetwork(httpContext)
            : ClientNetworkKey.NetworkOnly(httpContext);
}
