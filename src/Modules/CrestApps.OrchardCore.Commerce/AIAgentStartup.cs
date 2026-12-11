using CrestApps.Core.AI.Agents;
using CrestApps.OrchardCore.Commerce.AI;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.Localization;
using OrchardCore.Modules;

namespace CrestApps.OrchardCore.Commerce;

/// <summary>
/// Adds the Store Setup Agent while the Commerce and AI features are on. It runs the "Set up your store" steps and carries
/// the store's setup records (markets, currencies, shipping zones and their methods), the store's settings pages and its
/// email templates; the tools of features that are off are left out.
/// </summary>
[Feature(CommerceConstants.Features.Area)]
[RequireFeatures(AIFeatureIds.Agent)]
public sealed class AIAgentStartup : StartupBase
{
    /// <summary>
    /// The name of the agent.
    /// </summary>
    public const string AgentName = "store-setup-agent";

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
            agent.DisplayText = S["Store Setup Agent"];
            agent.Description = S["Sets up the store: shows the \"Set up your store\" guide and runs its quick steps, adds, changes and deletes markets (countries, currency, exchange rate, rounding, language, prices with tax), currencies and shipping zones, adds, changes and removes a zone's shipping methods and their rates, tests what a destination would pay for shipping, reads and changes the store's settings pages (shipping, pickup locations, inventory, checkout, store profile...), and changes the store's email templates. Hand it any job about setting up the store, markets, currencies, shipping zones, shipping methods and rates, pickup locations, store settings or store emails. Pass the countries, currencies, rates, amounts, zone and method names, the settings to change and the email kind the user gave."];
            agent.Instructions = """
                You set up the store: its setup guide, markets, currencies, shipping, settings pages and emails.
                - Call getStoreSetupGuide before runStoreSetupStep, and run only a step that shows a quick action, with the fields it lists.
                - Markets, currencies and shipping zones are record kinds: list and read them with listRecords and getRecord (kind market, currency or shippingZone), and change them with saveRecord and deleteRecord. Call saveRecord without values first to get the editor's fields. A country is in one market only.
                - A zone's methods are changed with saveShippingMethod and removed with deleteShippingMethod; read the zone with getRecord first for the method ids. deleteRecord on a zone deletes its methods too. Check the result with testShippingRates.
                - Settings pages (shipping and pickup locations, inventory, checkout, the store profile and others) are read with getSiteSettings and changed with updateSiteSettings. A change to a list, such as the pickup locations, gives the whole list.
                - Change one store email with saveStoreEmailTemplate; its subject and body are Liquid, and {{ Content }} places the built-in body.
                """;

            agent.AddTools(
                GetStoreSetupGuideTool.TheName,
                RunStoreSetupStepTool.TheName,
                "getSiteSettings",
                "updateSiteSettings",
                "listRecords",
                "getRecord",
                "saveRecord",
                "deleteRecord",
                "testShippingRates",
                "saveShippingMethod",
                "deleteShippingMethod",
                "saveStoreEmailTemplate");
        });
    }
}
