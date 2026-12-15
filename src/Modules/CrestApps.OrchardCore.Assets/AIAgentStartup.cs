using CrestApps.Core.AI.Agents;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.Localization;
using OrchardCore.Modules;

namespace CrestApps.OrchardCore.Assets;

/// <summary>
/// Adds the Assets Agent while the Assets and AI features are on: it keeps the asset register and the asset types. The
/// record tools that list and read the asset types join when AI Agent registers them.
/// </summary>
[Feature(AssetsConstants.Features.Assets)]
[RequireFeatures(AIFeatureIds.Agent)]
public sealed class AIAgentStartup : StartupBase
{
    /// <summary>
    /// The name of the agent that keeps the asset register.
    /// </summary>
    public const string AssetsAgentName = "assets-agent";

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
        services.AddAIAgent(AssetsAgentName, agent =>
        {
            agent.DisplayText = S["Assets Agent"];
            agent.Description = S["Works with the asset register: finds and reads assets with their warranty, hierarchy and meter reading history, creates, changes and deletes assets (type, owner, place, warranty, attribute values, documents and, with Fleet, vehicle and fleet details), records meter readings, and creates, changes and deletes asset types with their attributes and meters. Hand it any job about equipment, vehicles, tools or customer units, their warranty or meters, or the kinds of assets kept. Pass the asset names or numbers (such as A-000123), the type, owner and the values the user gave."];
            agent.Instructions = """
                You work with the asset register and the asset types.
                - Find an asset with listAssets and read it with getAsset before you change it with saveAsset; give getAsset history to see its readings over time. saveAsset changes only the fields you pass.
                - A new asset needs a type and a name. Find the types with listRecords and the assetType kind, and read one with getRecord to see its attributes and meters before you set attribute values.
                - deleteAsset is refused while other assets are inside the asset or anything still uses it; then set its status to Retired with saveAsset instead.
                - Record a meter reading with recordAssetMeterReading; a cumulative meter cannot go down.
                - saveAssetType replaces the whole list of attributes or meters you pass, so pass the ones to keep too. deleteAssetType is refused while assets use the type.
                """;

            agent.AddTools(
                "listAssets",
                "getAsset",
                "saveAsset",
                "deleteAsset",
                "recordAssetMeterReading",
                "saveAssetType",
                "deleteAssetType");

            agent.AddSupportingTools(
                "listRecords",
                "getRecord",
                "findParty");
        });
    }
}
