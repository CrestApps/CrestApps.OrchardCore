using CrestApps.Core.AI;
using CrestApps.OrchardCore.Marketing.AI;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.Localization;
using OrchardCore.Modules;

namespace CrestApps.OrchardCore.Marketing;

/// <summary>
/// Registers the campaign writing tools when the Marketing and AI Agent features are on, under Manage marketing as the
/// Campaigns page: <c>saveMarketingCampaign</c> creates or changes a draft campaign (the <c>marketingCampaign</c> record
/// kind names it as its save tool), <c>previewMarketingCampaign</c> renders it for a made-up recipient and
/// <c>getCampaignAudience</c> counts who it goes to. None of them sends, so none asks for approval.
/// </summary>
[Feature(MarketingConstants.Feature)]
[RequireFeatures(AIFeatureIds.Agent)]
public sealed class MarketingCampaignsAIToolsStartup : StartupBase
{
    internal readonly IStringLocalizer S;

    /// <summary>
    /// Initializes a new instance of the <see cref="MarketingCampaignsAIToolsStartup"/> class.
    /// </summary>
    /// <param name="stringLocalizer">The string localizer.</param>
    public MarketingCampaignsAIToolsStartup(IStringLocalizer<MarketingCampaignsAIToolsStartup> stringLocalizer)
    {
        S = stringLocalizer;
    }

    /// <inheritdoc />
    public override void ConfigureServices(IServiceCollection services)
    {
        services.AddCoreAITool<SaveMarketingCampaignTool>(SaveMarketingCampaignTool.TheName)
            .WithTitle(S["Save Marketing Campaign"])
            .WithDescription(S["Creates a draft email campaign or changes a draft or scheduled one: name, audience (segment or mailing list), sending address, subject, Liquid body and send time. Saving makes it a draft again; it never sends."])
            .WithCategory(S["Marketing"])
            .Selectable();

        services.AddCoreAITool<PreviewMarketingCampaignTool>(PreviewMarketingCampaignTool.TheName)
            .WithTitle(S["Preview Marketing Campaign"])
            .WithDescription(S["Renders a campaign's subject and Liquid body as a made-up recipient would get them, or returns the Liquid errors. Sends nothing."])
            .WithCategory(S["Marketing"])
            .Selectable();

        services.AddCoreAITool<GetCampaignAudienceTool>(GetCampaignAudienceTool.TheName)
            .WithTitle(S["Get Campaign Audience"])
            .WithDescription(S["Counts who a campaign would go to now: its segment's customers and how many can be emailed, or its mailing list's subscribed members. Never returns addresses."])
            .WithCategory(S["Marketing"])
            .Selectable();
    }
}
