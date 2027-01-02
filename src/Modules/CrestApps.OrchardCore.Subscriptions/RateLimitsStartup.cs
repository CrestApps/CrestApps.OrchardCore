using CrestApps.OrchardCore.Core.Throttling;
using CrestApps.OrchardCore.Subscriptions.Core;
using Microsoft.Extensions.DependencyInjection;
using OrchardCore.Modules;
using OrchardCore.RateLimits;

namespace CrestApps.OrchardCore.Subscriptions;

/// <summary>
/// The built-in limits of the installment down payment routes, of the page where a subscriber changes their card, of accepting the terms of a site and of changing a plan, listed read-only under Tools &gt; Rate Limits.
/// </summary>
[RequireFeatures(OrchardCoreFeatureIds.RateLimits)]
public sealed class RateLimitsStartup : StartupBase
{
    /// <inheritdoc/>
    public override void ConfigureServices(IServiceCollection services)
        => services.Configure<RateLimitsOptions>(options => options
            .AddClientGroupRateLimit(SubscriptionConstants.RateLimitGroups.InstallmentPayment, 60, TimeSpan.FromMinutes(1))
            .AddClientGroupRateLimit(SubscriptionConstants.RateLimitGroups.SubscriptionCard, 20, TimeSpan.FromMinutes(1))
            .AddClientGroupRateLimit(SubscriptionConstants.RateLimitGroups.SiteTerms, 20, TimeSpan.FromMinutes(1))
            .AddClientGroupRateLimit(SubscriptionConstants.RateLimitGroups.SubscriptionPlanChange, 20, TimeSpan.FromMinutes(1))
            .AddJsonRejectionHandler(SubscriptionConstants.InstallmentPlans.BeginPaymentRouteName, SubscriptionConstants.InstallmentPlans.PaymentStatusRouteName));
}
