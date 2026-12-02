using CrestApps.OrchardCore.AI.Agent.AIModels;
using CrestApps.OrchardCore.AI.Agent.ApiKeys;
using CrestApps.OrchardCore.AI.Agents;
using CrestApps.OrchardCore.AI.Core;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.Localization;
using OrchardCore.Modules;

namespace CrestApps.OrchardCore.AI.Agent.Agents;

/// <summary>
/// Adds the AI Models Agent while the AI feature is on. It carries the tools for AI deployments, their prices and
/// voices; the connection tool joins when connection management is on, and the API key tools when the AI API is on.
/// </summary>
[RequireFeatures(AIConstants.Feature.Area)]
public sealed class AIModelsAgentStartup : StartupBase
{
    /// <summary>
    /// The name of the agent.
    /// </summary>
    public const string AgentName = "ai-models-agent";

    internal readonly IStringLocalizer S;

    /// <summary>
    /// Initializes a new instance of the <see cref="AIModelsAgentStartup"/> class.
    /// </summary>
    /// <param name="stringLocalizer">The string localizer.</param>
    public AIModelsAgentStartup(IStringLocalizer<AIModelsAgentStartup> stringLocalizer)
    {
        S = stringLocalizer;
    }

    /// <inheritdoc/>
    public override void ConfigureServices(IServiceCollection services)
    {
        services.AddAIAgent(AgentName, agent =>
        {
            agent.DisplayText = S["AI Models Agent"];
            agent.Description = S["Works with the AI models the site uses: lists the AI provider connections, lists, creates, edits and deletes AI deployments and sets their prices for cost estimates, finds and deletes text-to-speech voices, and lists, turns on or off, sets the expiry of and revokes AI API keys. Hand it any job about AI providers and connections, model deployments, model prices, voices or API keys. Pass the provider, connection, deployment, model, voice or key names or ids, and the prices and dates the user gave."];
            agent.Instructions = """
                You work with the site's AI provider connections, deployments, voices and API keys.
                - Find the connection with listAIProviderConnections and the existing deployments with listAIDeployments before you create or change a deployment with saveAIDeployment.
                - Keys are never taken or shown. When a deployment needs a key, give the admin page link the result returns and say that a person enters the key there. Connections are only listed here; a person creates and changes them on their admin page.
                - setAIDeploymentPricing only changes the cost estimates in the usage reports. Give the currency and the price per meter, such as per 1,000,000 input tokens.
                - To find a voice id for a profile or persona, search with listAIVoices. deleteAIVoice deletes the voice at the provider and cannot be undone.
                - saveAIApiKey only turns a key on or off and sets or removes its expiry. A new key, or a change to its name, scopes, roles, web sites or profiles, is made on the API keys page.
                """;

            agent.AddTools(
                ListAIProviderConnectionsTool.TheName,
                ListAIDeploymentsTool.TheName,
                SaveAIDeploymentTool.TheName,
                DeleteAIDeploymentTool.TheName,
                SetAIDeploymentPricingTool.TheName,
                ListAIVoicesTool.TheName,
                DeleteAIVoiceTool.TheName,
                ListAIApiKeysTool.TheName,
                SaveAIApiKeyTool.TheName,
                DeleteAIApiKeyTool.TheName);
        });
    }
}
