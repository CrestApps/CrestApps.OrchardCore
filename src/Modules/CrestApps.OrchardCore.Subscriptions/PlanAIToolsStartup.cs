using CrestApps.Core.AI;
using CrestApps.OrchardCore.AI;
using CrestApps.OrchardCore.Subscriptions.AI;
using CrestApps.OrchardCore.Subscriptions.Core;
using CrestApps.OrchardCore.Subscriptions.Core.Models;
using CrestApps.OrchardCore.Subscriptions.Models;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.Localization;
using OrchardCore.Modules;

namespace CrestApps.OrchardCore.Subscriptions;

/// <summary>
/// Registers <c>setSubscriptionPlanEntitlements</c> when the Subscriptions, Roles and AI features are on: the roles a
/// plan grants its subscribers, with the Subscription Entitlement card's rule. It needs <c>EditContent</c> on the plan and
/// publishes the change unless asked to save a draft. The generic content tool no longer changes that part, so a raw change can't
/// make a plan grant a role the site doesn't have.
/// </summary>
[Feature(SubscriptionConstants.Features.Area)]
[RequireFeatures(AIFeatureIds.Agent, OrchardCoreFeatureIds.Roles)]
public sealed class PlanEntitlementsAIToolsStartup : StartupBase
{
    internal readonly IStringLocalizer S;

    /// <summary>
    /// Initializes a new instance of the <see cref="PlanEntitlementsAIToolsStartup"/> class.
    /// </summary>
    /// <param name="stringLocalizer">The string localizer.</param>
    public PlanEntitlementsAIToolsStartup(IStringLocalizer<PlanEntitlementsAIToolsStartup> stringLocalizer)
    {
        S = stringLocalizer;
    }

    /// <inheritdoc/>
    public override void ConfigureServices(IServiceCollection services)
    {
        services.AddCoreAITool<SetSubscriptionPlanEntitlementsTool>(SetSubscriptionPlanEntitlementsTool.TheName)
            .WithTitle(S["Set Subscription Plan Entitlements"])
            .WithDescription(S["Sets the roles a subscription plan grants its subscribers while their subscription is current, replacing the list; each must be a role the site has, never Anonymous, Authenticated or Administrator. Publishes the change unless asked to save a draft. Subscriptions that already started keep the roles they were sold."])
            .WithCategory(S["Subscriptions"])
            .AsSecurity()
            .Selectable();

        services.AddAIContentPartGuard(
            nameof(SubscriptionEntitlementPart),
            "the plan's Subscription Entitlement card keeps only roles the site has",
            SetSubscriptionPlanEntitlementsTool.TheName);
    }
}

/// <summary>
/// Registers <c>setProductSiteSetup</c> when the Subscriptions - Sites and AI features are on: the setup recipe and
/// feature profile of the sites a plan sells, with the Tenant Onboarding card's rules. It needs <c>EditContent</c> on the
/// plan and publishes the change unless asked to save a draft. The generic content tool no longer changes that part, so a site
/// can't be sold with a recipe or profile that doesn't exist.
/// </summary>
[Feature(SubscriptionConstants.Features.Tenants)]
[RequireFeatures(AIFeatureIds.Agent)]
public sealed class SiteSetupAIToolsStartup : StartupBase
{
    internal readonly IStringLocalizer S;

    /// <summary>
    /// Initializes a new instance of the <see cref="SiteSetupAIToolsStartup"/> class.
    /// </summary>
    /// <param name="stringLocalizer">The string localizer.</param>
    public SiteSetupAIToolsStartup(IStringLocalizer<SiteSetupAIToolsStartup> stringLocalizer)
    {
        S = stringLocalizer;
    }

    /// <inheritdoc/>
    public override void ConfigureServices(IServiceCollection services)
    {
        services.AddCoreAITool<SetProductSiteSetupTool>(SetProductSiteSetupTool.TheName)
            .WithTitle(S["Set Product Site Setup"])
            .WithDescription(S["Sets how the sites a plan sells are set up: the setup recipe each new site is created from and, when feature profiles are on, the feature profile that limits what it can turn on. Fields left out keep their values. Publishes the change unless asked to save a draft; sites already bought keep their setup."])
            .WithCategory(S["Subscriptions"])
            .Selectable();

        services.AddAIContentPartGuard(
            nameof(TenantOnboardingPart),
            "the plan's Tenant Onboarding card checks the setup recipe and the feature profile",
            SetProductSiteSetupTool.TheName);
    }
}
