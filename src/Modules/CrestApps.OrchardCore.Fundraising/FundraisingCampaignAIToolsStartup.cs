using CrestApps.Core.AI;
using CrestApps.OrchardCore.AI;
using CrestApps.OrchardCore.Fundraising.AI;
using CrestApps.OrchardCore.Fundraising.Models;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.Localization;
using OrchardCore.Modules;

namespace CrestApps.OrchardCore.Fundraising;

/// <summary>
/// Registers the campaign settings and donor tools (issue #1412, M3 and M6) when the Fundraising and AI Agent features are
/// on: <c>saveFundraisingCampaignSettings</c>, which needs <c>EditContent</c> on the campaign and publishes the change unless asked to save a draft, and <c>listMyDonations</c>, which lists only the signed-in donor's own donations. The generic content tool
/// leaves the Fundraising campaign part to <c>saveFundraisingCampaignSettings</c>.
/// </summary>
[Feature(FundraisingConstants.Feature)]
[RequireFeatures(AIFeatureIds.Agent)]
public sealed class FundraisingCampaignAIToolsStartup : StartupBase
{
    internal readonly IStringLocalizer S;

    /// <summary>
    /// Initializes a new instance of the <see cref="FundraisingCampaignAIToolsStartup"/> class.
    /// </summary>
    /// <param name="stringLocalizer">The string localizer.</param>
    public FundraisingCampaignAIToolsStartup(IStringLocalizer<FundraisingCampaignAIToolsStartup> stringLocalizer)
    {
        S = stringLocalizer;
    }

    /// <inheritdoc />
    public override void ConfigureServices(IServiceCollection services)
    {
        services.AddCoreAITool<SaveFundraisingCampaignSettingsTool>(SaveFundraisingCampaignSettingsTool.TheName)
            .WithTitle(S["Save Fundraising Campaign Settings"])
            .WithDescription(S["Sets a fundraising campaign's goal, end date, suggested amounts, least gift and whether donations get a tax receipt, with its editor's checks. Publishes the change unless asked to save a draft."])
            .WithCategory(S["Fundraising"])
            .Selectable();

        services.AddCoreAITool<ListMyDonationsTool>(ListMyDonationsTool.TheName)
            .WithTitle(S["List My Donations"])
            .WithDescription(S["For the signed-in donor: lists their own donations with the campaign, amount, refunds, receipt number and the link to each receipt."])
            .WithCategory(S["Fundraising"])
            .Selectable();

        services.AddAIContentPartGuard(
            nameof(FundraisingCampaignPart),
            "the campaign editor checks the goal, the suggested amounts and the least gift",
            SaveFundraisingCampaignSettingsTool.TheName);
    }
}
