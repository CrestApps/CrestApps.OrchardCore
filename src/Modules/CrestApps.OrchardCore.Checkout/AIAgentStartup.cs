using CrestApps.Core.AI.Agents;
using CrestApps.OrchardCore.Checkout.AI;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.Localization;
using OrchardCore.Modules;

namespace CrestApps.OrchardCore.Checkout;

/// <summary>
/// Adds the Marketing Agent while the Checkout and AI features are on. It carries the coupon tools; the email campaign
/// tools join when the Marketing feature is on.
/// </summary>
[Feature(CheckoutConstants.Features.Area)]
[RequireFeatures(AIFeatureIds.Agent)]
public sealed class AIAgentStartup : StartupBase
{
    /// <summary>
    /// The name of the agent.
    /// </summary>
    public const string AgentName = "marketing-agent";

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
            agent.DisplayText = S["Marketing agent"];
            agent.Description = S["Works with the store's email campaigns and discounts: reads campaigns and customer segments with their audience size, sends a campaign's test email, sends, schedules or cancels a campaign, lists, reads, creates, changes and deletes coupons and automatic discounts, generates batches of coupon codes, and lists and sends text message broadcasts to CRM contacts. Hand it any job about marketing emails, email campaigns, customer segments, coupons, discount codes, automatic discounts or a message to many contacts at once. Pass the campaign, segment or coupon name or code, the discount and what it applies to, the dates and use limits, the test email address, and the contact ids and the text of a broadcast the user gave."];
            agent.Instructions = """
                You work with the store's email campaigns, customer segments, coupons and text message broadcasts.
                - Find campaigns and segments with listRecords and getRecord and the kind marketingCampaign or marketingSegment; listRecords with no kind lists the kinds. Both kinds are read-only here: a campaign's content is written on its admin page.
                - Size the audience with getMarketingSegment before you send a campaign. When the job gives a test address, send a test with sendMarketingCampaignTest before sendMarketingCampaign; sent emails can't be recalled.
                - cancelMarketingCampaign stops a scheduled or sending campaign for good; emails already sent stay sent.
                - Find the coupon with listCoupons or getCoupon before you change it with saveCoupon or delete it with deleteCoupon. Deleting a coupon also deletes its generated codes.
                - generateCouponCodes doesn't work for an automatic discount and never returns the codes; give the download link it returns.
                - sendMessagingBroadcast reaches real customers and costs carrier fees: send only the text the job gives, and only when it asks you to send. It goes to existing CRM contacts by contact id, never to typed numbers.
                """;

            agent.AddTools(
                "getMarketingSegment",
                "sendMarketingCampaignTest",
                "sendMarketingCampaign",
                "cancelMarketingCampaign",
                "listMessagingBroadcasts",
                "sendMessagingBroadcast",
                ListCouponsTool.TheName,
                GetCouponTool.TheName,
                SaveCouponTool.TheName,
                DeleteCouponTool.TheName,
                GenerateCouponCodesTool.TheName,
                "listRecords",
                "getRecord");
        });
    }
}
