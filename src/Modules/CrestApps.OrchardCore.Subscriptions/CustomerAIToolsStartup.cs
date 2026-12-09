using CrestApps.Core.AI;
using CrestApps.OrchardCore.Subscriptions.AI;
using CrestApps.OrchardCore.Subscriptions.Core;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.Localization;
using OrchardCore.Modules;

namespace CrestApps.OrchardCore.Subscriptions;

/// <summary>
/// Registers the signed-in customer's own subscription tools when the Subscriptions and AI features are on:
/// <c>listMySubscriptions</c>, and <c>cancelMySubscription</c>, which asks for approval as the admin
/// <c>cancelSubscription</c> does. Both need <c>ManageOwnSubscriptions</c>, as the customer's subscription pages, act only
/// for the caller and read someone else's subscription as not found.
/// </summary>
[Feature(SubscriptionConstants.Features.Area)]
[RequireFeatures(AIFeatureIds.Agent)]
public sealed class MySubscriptionsAIToolsStartup : StartupBase
{
    internal readonly IStringLocalizer S;

    /// <summary>
    /// Initializes a new instance of the <see cref="MySubscriptionsAIToolsStartup"/> class.
    /// </summary>
    /// <param name="stringLocalizer">The string localizer.</param>
    public MySubscriptionsAIToolsStartup(IStringLocalizer<MySubscriptionsAIToolsStartup> stringLocalizer)
    {
        S = stringLocalizer;
    }

    /// <inheritdoc/>
    public override void ConfigureServices(IServiceCollection services)
    {
        services.AddCoreAITool<ListMySubscriptionsTool>(ListMySubscriptionsTool.TheName)
            .WithTitle(S["List My Subscriptions"])
            .WithDescription(S["Lists the signed-in customer's own subscriptions: plan, status, whether they still have access, amount, how often it bills, the next billing date and when the paid period ends. Acts only for the signed-in customer."])
            .WithCategory(S["Subscriptions"])
            .Selectable();

        services.AddCoreAITool<CancelMySubscriptionTool>(CancelMySubscriptionTool.TheName)
            .WithTitle(S["Cancel My Subscription"])
            .WithDescription(S["Cancels one of the signed-in customer's own subscriptions, at the end of the period already paid for (the default) or now, and stops the billing. It never refunds and can't be undone: the customer subscribes again. Acts only for the signed-in customer."])
            .WithCategory(S["Subscriptions"])
            .AsDestructive()
            .Selectable();
    }
}

/// <summary>
/// Registers <c>listMySites</c> when the Subscriptions - Sites and AI features are on: the sites the signed-in customer
/// bought, as their My Sites page lists them. It needs <c>ManageOwnSubscriptions</c>, as that page.
/// </summary>
[Feature(SubscriptionConstants.Features.Tenants)]
[RequireFeatures(AIFeatureIds.Agent)]
public sealed class MySitesAIToolsStartup : StartupBase
{
    internal readonly IStringLocalizer S;

    /// <summary>
    /// Initializes a new instance of the <see cref="MySitesAIToolsStartup"/> class.
    /// </summary>
    /// <param name="stringLocalizer">The string localizer.</param>
    public MySitesAIToolsStartup(IStringLocalizer<MySitesAIToolsStartup> stringLocalizer)
    {
        S = stringLocalizer;
    }

    /// <inheritdoc/>
    public override void ConfigureServices(IServiceCollection services)
    {
        services.AddCoreAITool<ListMySitesTool>(ListMySitesTool.TheName)
            .WithTitle(S["List My Sites"])
            .WithDescription(S["Lists the sites the signed-in customer bought: name, whether each is being created, retrying, ready or needs help, its address once ready, and when it was bought. Acts only for the signed-in customer."])
            .WithCategory(S["Subscriptions"])
            .Selectable();
    }
}
