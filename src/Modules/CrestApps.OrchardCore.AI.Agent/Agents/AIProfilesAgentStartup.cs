using CrestApps.OrchardCore.AI.Agent.Personas;
using CrestApps.OrchardCore.AI.Agent.Profiles;
using CrestApps.OrchardCore.AI.Agent.ProfileTemplates;
using CrestApps.OrchardCore.AI.Agents;
using CrestApps.OrchardCore.AI.Core;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.Localization;
using OrchardCore.Modules;

namespace CrestApps.OrchardCore.AI.Agent.Agents;

/// <summary>
/// Adds the AI Profiles Agent while the AI feature is on. It carries the tools for AI profiles, agents and profile
/// templates; the persona tools join when the AI Personas feature is on.
/// </summary>
[RequireFeatures(AIConstants.Feature.Area)]
public sealed class AIProfilesAgentStartup : StartupBase
{
    /// <summary>
    /// The name of the agent.
    /// </summary>
    public const string AgentName = "ai-profiles-agent";

    internal readonly IStringLocalizer S;

    /// <summary>
    /// Initializes a new instance of the <see cref="AIProfilesAgentStartup"/> class.
    /// </summary>
    /// <param name="stringLocalizer">The string localizer.</param>
    public AIProfilesAgentStartup(IStringLocalizer<AIProfilesAgentStartup> stringLocalizer)
    {
        S = stringLocalizer;
    }

    /// <inheritdoc/>
    public override void ConfigureServices(IServiceCollection services)
    {
        services.AddAIAgent(AgentName, agent =>
        {
            agent.DisplayText = S["AI Profiles Agent"];
            agent.Description = S["Works with the site's AI profiles, the assistants and agents people chat with: lists and reads them, creates and edits their instructions and settings, sets which tools, tool instances and agents they use, checks what would stop one working, sends one a test message, lists and restores their saved versions and deletes them. It also manages AI profile templates, including speaking styles and guardrail topics, and AI personas. Hand it any job about AI assistants, AI agents, AI profiles and their capabilities, profile templates or personas. Pass the profile, template or persona names or ids and every setting the user gave."];
            agent.Instructions = """
                You work with the site's AI profiles, agents, profile templates and personas.
                - Find a profile with listAIProfiles and read it with viewAIProfile before you change it. To start a new one from a template, find the template with listAIProfileTemplates and pass its id to saveAIProfile as templateId.
                - saveAIProfile sets the texts, deployments, model settings, persona and prompt templates. Set tools, tool instances and agents with setAIProfileCapabilities, after listAITools shows what may be attached.
                - After a change, check the profile with diagnoseAIProfile. Use testAIProfile only when the job asks to try a profile: every test is a paid model call.
                - To undo a change, find the version with listAIProfileVersions (pass versionId to see the differences) and bring it back with restoreAIProfileVersion.
                - A change to a persona or to a SystemPrompt template reaches every profile that uses it from its next message. listAIPersonas shows the profiles linked to each persona.
                """;

            agent.AddTools(
                ListAIProfilesTool.TheName,
                ViewAIProfileTool.TheName,
                SaveAIProfileTool.TheName,
                DeleteAIProfileTool.TheName,
                DiagnoseAIProfileTool.TheName,
                TestAIProfileTool.TheName,
                SetAIProfileCapabilitiesTool.TheName,
                ListAIProfileVersionsTool.TheName,
                RestoreAIProfileVersionTool.TheName,
                ListAIToolsTool.TheName,
                ListAIProfileTemplatesTool.TheName,
                SaveAIProfileTemplateTool.TheName,
                DeleteAIProfileTemplateTool.TheName,
                ListAIPersonasTool.TheName,
                SaveAIPersonaTool.TheName,
                DeleteAIPersonaTool.TheName);
        });
    }
}
