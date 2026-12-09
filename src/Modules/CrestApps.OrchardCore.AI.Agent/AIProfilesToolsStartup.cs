using CrestApps.Core.AI;
using CrestApps.OrchardCore.AI.Agent.Profiles;
using CrestApps.OrchardCore.AI.Agent.ProfileTemplates;
using CrestApps.OrchardCore.AI.Core;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.DependencyInjection.Extensions;
using Microsoft.Extensions.Localization;
using OrchardCore.Modules;

namespace CrestApps.OrchardCore.AI.Agent;

/// <summary>
/// Registers the tools that list, create, change, version, test and delete AI profiles and agents, and the tools for
/// profile templates. Every tool that changes something refuses to change the assistant that runs it, and checks the
/// tools it gives a profile that visitors can reach.
/// </summary>
[RequireFeatures(AIFeatureIds.Area)]
public sealed class AIProfilesToolsStartup : StartupBase
{
    internal readonly IStringLocalizer S;

    /// <summary>
    /// Initializes a new instance of the <see cref="AIProfilesToolsStartup"/> class.
    /// </summary>
    /// <param name="stringLocalizer">The string localizer.</param>
    public AIProfilesToolsStartup(IStringLocalizer<AIProfilesToolsStartup> stringLocalizer)
    {
        S = stringLocalizer;
    }

    /// <inheritdoc/>
    public override void ConfigureServices(IServiceCollection services)
    {
        services.TryAddScoped<IPublishedChatWidgetFinder, PublishedChatWidgetFinder>();

        services.AddCoreAITool<ListAIToolsTool>(ListAIToolsTool.TheName)
            .WithTitle(S["List AI Tools"])
            .WithDescription(S["Lists what can be attached to a profile: registered tools by category (with whether they ask for approval and whether they are safe for visitors), tool instances, and agent profiles. Only items the current user may attach are returned."])
            .WithCategory(S["AI Profiles"])
            .Selectable();

        services.AddCoreAITool<SaveAIProfileTool>(SaveAIProfileTool.TheName)
            .WithTitle(S["Save AI Profile"])
            .WithDescription(S["Creates a profile or agent (from scratch, or from a profile template with templateId), or updates one by id: title, description, type, instructions, welcome message, deployments, model parameters, persona and prompt templates. It does not change tools, agents or connections (use setAIProfileCapabilities) and cannot change the assistant that is running or its agents."])
            .WithCategory(S["AI Profiles"])
            .Selectable();

        services.AddCoreAITool<SetAIProfileCapabilitiesTool>(SetAIProfileCapabilitiesTool.TheName)
            .WithTitle(S["Set AI Profile Capabilities"])
            .WithDescription(S["Sets which tools, tool instances, agents, MCP connections and A2A connections a profile can use, and for an agent whether it may run its tools and whether it is always available. Refused for the running assistant and for tools and connections that are unsafe on a profile visitors can reach."])
            .WithCategory(S["AI Profiles"])
            .AsSecurity()
            .Selectable();

        services.AddCoreAITool<GetAIProfileSettingsTool>(GetAIProfileSettingsTool.TheName)
            .WithTitle(S["Get AI Profile Settings"])
            .WithDescription(S["Reads the sections of a profile's or stored profile template's editor as its admin page shows them (analytics, data extraction, post-session tasks, guardrails, data privacy, prompt security, session, voice, speech, response handler, admin menu, memory, documents, WebMCP, orchestrators, flow...). Without sections it lists every section and its fields; with sections it returns their values and field schema. Secrets are never shown."])
            .WithCategory(S["AI Profiles"])
            .Selectable();

        services.AddCoreAITool<UpdateAIProfileSettingsTool>(UpdateAIProfileSettingsTool.TheName)
            .WithTitle(S["Update AI Profile Settings"])
            .WithDescription(S["Changes fields of a profile's or stored profile template's editor, keyed by section and field as getAIProfileSettings returns them, by replaying the editor as its admin page does. A profile change is saved as a new version. Refused for the running assistant, for shipped templates and when the tools or connections it ends up with break the rules of setAIProfileCapabilities."])
            .WithCategory(S["AI Profiles"])
            .AsSecurity()
            .Selectable();

        services.AddCoreAITool<ListAIPromptTemplatesTool>(ListAIPromptTemplatesTool.TheName)
            .WithTitle(S["List AI Prompt Templates"])
            .WithDescription(S["Lists the prompt templates the profile editor's picker offers, including the ones modules ship, with category, description and parameters, so saveAIProfile can select them."])
            .WithCategory(S["AI Profiles"])
            .Selectable();

        services.AddCoreAITool<DeleteAIProfileTool>(DeleteAIProfileTool.TheName)
            .WithTitle(S["Delete AI Profile"])
            .WithDescription(S["Deletes one profile by id; it cannot be restored. Refused for a profile marked not removable, the running assistant and its agents, a profile people or clients can reach (chat widget, admin chat, API key, visitors) and a profile another profile uses as an agent."])
            .WithCategory(S["AI Profiles"])
            .AsDestructive()
            .Selectable();

        services.AddCoreAITool<DiagnoseAIProfileTool>(DiagnoseAIProfileTool.TheName)
            .WithTitle(S["Diagnose AI Profile"])
            .WithDescription(S["Checks one profile for what would stop it working: whether its chat and utility deployments exist and the chat one supports tool calling, whether every tool, tool instance and agent it names still exists, and whether its persona and data source exist. Returns each check with a fix."])
            .WithCategory(S["AI Profiles"])
            .Selectable();

        services.AddCoreAITool<ListAIProfileVersionsTool>(ListAIProfileVersionsTool.TheName)
            .WithTitle(S["List AI Profile Versions"])
            .WithDescription(S["Lists a profile's saved versions (number, date, author, note). With versionId it also returns the field-by-field differences against the current profile or another version."])
            .WithCategory(S["AI Profiles"])
            .Selectable();

        services.AddCoreAITool<RestoreAIProfileVersionTool>(RestoreAIProfileVersionTool.TheName)
            .WithTitle(S["Restore AI Profile Version"])
            .WithDescription(S["Restores a profile to a saved version; the restore is saved as a new version, so it can be undone. It can bring back earlier tools and instructions, so the same refusals as setAIProfileCapabilities apply."])
            .WithCategory(S["AI Profiles"])
            .AsSecurity()
            .Selectable();

        services.AddCoreAITool<TestAIProfileTool>(TestAIProfileTool.TheName)
            .WithTitle(S["Test AI Profile"])
            .WithDescription(S["Sends one message to a profile and returns its reply, with the profile's tools turned off. Use it to check an edit. It makes a paid model call."])
            .WithCategory(S["AI Profiles"])
            .AsExternal()
            .Selectable();

        services.AddCoreAITool<ListAIProfileTemplatesTool>(ListAIProfileTemplatesTool.TheName)
            .WithTitle(S["List AI Profile Templates"])
            .WithDescription(S["Lists templates with source (Profile or SystemPrompt), category, title, whether they are shipped with a module (read-only) and whether their scenario is available. Filter by source, category (for example speaking styles or guardrail topics) or name. With id it returns one template's full content: instructions, profile settings, tool and agent names."])
            .WithCategory(S["AI Profile Templates"])
            .Selectable();

        services.AddCoreAITool<SaveAIProfileTemplateTool>(SaveAIProfileTemplateTool.TheName)
            .WithTitle(S["Save AI Profile Template"])
            .WithDescription(S["Creates or updates a stored template of source Profile or SystemPrompt, including a speaking style or guardrail topic (set category). A SystemPrompt template changes every profile that selects it from the next message, so it cannot be one the running assistant uses. Shipped templates cannot be changed."])
            .WithCategory(S["AI Profile Templates"])
            .Selectable();

        services.AddCoreAITool<DeleteAIProfileTemplateTool>(DeleteAIProfileTemplateTool.TheName)
            .WithTitle(S["Delete AI Profile Templates"])
            .WithDescription(S["Deletes stored templates by id. Profiles that selected a deleted SystemPrompt template lose that block of instructions."])
            .WithCategory(S["AI Profile Templates"])
            .AsDestructive()
            .Selectable();
    }
}
