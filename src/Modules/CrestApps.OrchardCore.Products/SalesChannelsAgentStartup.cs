using CrestApps.Core.AI.Agents;
using CrestApps.OrchardCore.Products.AI;
using CrestApps.OrchardCore.Products.Core;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.Localization;
using OrchardCore.Modules;

namespace CrestApps.OrchardCore.Products;

/// <summary>
/// Adds the Sales Channels Agent while the Product feeds and AI features are on: the product feed for Google, Meta and
/// TikTok and a product's feed details, and, when Agentic Commerce is on, the AI agent product feed, its ACP feed API
/// targets, the AI agent platforms and the checkouts AI agents opened.
/// </summary>
[Feature(ProductConstants.Feature.Feeds)]
[RequireFeatures(AIFeatureIds.Agent)]
public sealed class SalesChannelsAgentStartup : StartupBase
{
    /// <summary>
    /// The name of the agent.
    /// </summary>
    public const string AgentName = "sales-channels-agent";

    internal readonly IStringLocalizer S;

    /// <summary>
    /// Initializes a new instance of the <see cref="SalesChannelsAgentStartup"/> class.
    /// </summary>
    /// <param name="stringLocalizer">The string localizer.</param>
    public SalesChannelsAgentStartup(IStringLocalizer<SalesChannelsAgentStartup> stringLocalizer)
    {
        S = stringLocalizer;
    }

    /// <inheritdoc/>
    public override void ConfigureServices(IServiceCollection services)
    {
        services.AddAIAgent(AgentName, agent =>
        {
            agent.DisplayText = S["Sales Channels Agent"];
            agent.Description = S["Works with where the store's products are sold besides its own pages: checks the product feed for Google, Meta and TikTok and changes its access key, sets a product's feed details (brand, GTIN, MPN, condition, category, left out of feeds, shown to AI agents), checks and pushes the AI agent product feed, adds, changes and removes its ACP feed API targets, changes the feed settings, manages the AI agent platforms, and lists the checkouts AI agents opened. Hand it any job about product feeds, shopping channels, Google Shopping, ChatGPT or other AI agents selling the store's products, feed targets or agent checkouts. Pass the product names or ids, the feed details, the target's address, country and currency, and the platform's name."];
            agent.Instructions = """
                You work with the store's sales channels: the shopping product feed, the AI agent product feed and AI agent platforms.
                - Check a feed with getProductFeedStatus or getAgentFeedStatus before you fix it, and run pushAgentFeeds after a fix instead of waiting for the nightly push.
                - Find a product with listProducts, then fix what a feed leaves out with setProductFeedDetails; it publishes the change unless the job asks for a draft.
                - regenerateProductFeedKey stops every feed address already given to a shopping channel; say so in your report.
                - Add, change or remove an ACP feed API target with saveAgentFeedTarget. Its key is entered on the Agent feeds settings page only, so a new target is added off; say so.
                - Other feed settings (countries, SFTP) are read with getSiteSettings and changed with updateSiteSettings.
                - AI agent platforms are the record kind agentPlatform: listRecords, getRecord, saveRecord and deleteRecord.
                """;

            agent.AddTools(
                ListProductsTool.TheName,
                GetProductFeedStatusTool.TheName,
                RegenerateProductFeedKeyTool.TheName,
                SetProductFeedDetailsTool.TheName,
                "getAgentFeedStatus",
                "pushAgentFeeds",
                "saveAgentFeedTarget",
                "listAgentCheckouts",
                "getSiteSettings",
                "updateSiteSettings",
                "listRecords",
                "getRecord",
                "saveRecord",
                "deleteRecord");
        });
    }
}
