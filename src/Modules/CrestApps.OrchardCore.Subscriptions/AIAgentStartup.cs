using CrestApps.Core.AI.Agents;
using CrestApps.OrchardCore.Subscriptions.AI;
using CrestApps.OrchardCore.Subscriptions.Core;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.Localization;
using OrchardCore.Modules;

namespace CrestApps.OrchardCore.Subscriptions;

/// <summary>
/// Adds the Subscriptions Agent while the Subscriptions and AI features are on. The tools for plan roles (Roles), site
/// setup and provisioning jobs (Subscriptions - Sites), installment plans, memberships, products and site settings join
/// when their features are on.
/// </summary>
[Feature(SubscriptionConstants.Features.Area)]
[RequireFeatures(AIFeatureIds.Agent)]
public sealed class AIAgentStartup : StartupBase
{
    /// <summary>
    /// The name of the agent.
    /// </summary>
    public const string AgentName = "subscriptions-agent";

    internal readonly IStringLocalizer S;

    /// <summary>
    /// Initializes a new instance of the <see cref="AIAgentStartup"/> class.
    /// </summary>
    /// <param name="stringLocalizer">The string localizer.</param>
    public AIAgentStartup(IStringLocalizer<AIAgentStartup> stringLocalizer)
    {
        S = stringLocalizer;
    }

    /// <inheritdoc/>
    public override void ConfigureServices(IServiceCollection services)
    {
        services.AddAIAgent(AgentName, agent =>
        {
            agent.DisplayText = S["Subscriptions Agent"];
            agent.Description = S["Works with recurring and installment billing: finds and reads subscription agreements and pauses, resumes or cancels them, sets the roles a subscription plan grants and how the sites a plan sells are set up, reads and changes the subscription settings (the roles given to users who complete a subscription included), finds and reads installment plans, creates draft plans, charges a scheduled payment and cancels plans, retries or closes the jobs that create the sites customers bought, and lists and ends memberships. Hand it any job about subscriptions, subscription plans and what they grant, paused or past-due billing, installment or payment plans, sold sites that weren't created, or memberships. Pass the subscription, plan or membership id or name, the customer's user id, the roles, the amounts, currency and dates, the payment number, and the reason the user gave."];
            agent.Instructions = """
                You work with subscriptions, installment plans, site provisioning jobs and memberships.
                - Find the agreement with listSubscriptions and read it with getSubscription before you pause, resume or cancel it. Resuming bills the customer again; cancelSubscription can't be undone and never refunds.
                - Subscription plans are products: find a plan with listProducts. setSubscriptionPlanEntitlements sets the roles it grants (the whole list) and setProductSiteSetup the setup recipe and feature profile of the sites it sells. Both publish the change unless the job asks for a draft; subscriptions and sites already bought keep what they got.
                - The roles given to users who complete a subscription, and the other subscription settings, are on the settings group "subscriptions": read them with getSiteSettings and change them with updateSiteSettings, giving the whole list of roles with each one selected or not.
                - Read the plan with getInstallmentPlan before you charge or cancel it. chargeInstallmentPayment takes the payment number with its amount and currency from the plan's schedule and a new idempotency key.
                - createInstallmentPlan needs the customer's user id and only makes a draft; give the link it returns, where staff take the first payment by card.
                - Find sites that were paid for but not created with listSiteProvisioningJobs (status Abandoned). resolveSiteProvisioningJob retries one, or marks it created with the site's URL when it was made by hand.
                - Find the membership with listMemberships before endMembership; ending one removes the member from its roles and refunds nothing.
                """;

            agent.AddTools(
                ListSubscriptionsTool.TheName,
                GetSubscriptionTool.TheName,
                SetSubscriptionPausedTool.TheName,
                CancelSubscriptionTool.TheName,
                "listProducts",
                SetSubscriptionPlanEntitlementsTool.TheName,
                SetProductSiteSetupTool.TheName,
                "getSiteSettings",
                "updateSiteSettings",
                ListInstallmentPlansTool.TheName,
                GetInstallmentPlanTool.TheName,
                CreateInstallmentPlanTool.TheName,
                ChargeInstallmentPaymentTool.TheName,
                CancelInstallmentPlanTool.TheName,
                ListSiteProvisioningJobsTool.TheName,
                ResolveSiteProvisioningJobTool.TheName,
                "listMemberships",
                "endMembership");

            agent.AddSupportingTools("searchForUsers");
        });
    }
}
