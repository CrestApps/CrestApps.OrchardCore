using System.Globalization;
using OrchardCore.Localization;
using OrchardCore.Security.Permissions;

namespace CrestApps.OrchardCore.AI.Core;

/// <summary>
/// Represents the AI permissions.
/// </summary>
public static class AIPermissions
{
    /// <summary>
    /// Gets the permission to manage AI provider connections.
    /// </summary>
    public static readonly Permission ManageProviderConnections = new("ManageProviderConnections", LocalizationSource.Create("Manage AI provider connections", typeof(AIPermissions)));

    /// <summary>
    /// Gets the permission to manage AI profiles.
    /// </summary>
    public static readonly Permission ManageAIProfiles = new("ManageAIProfiles", LocalizationSource.Create("Manage AI profiles", typeof(AIPermissions)));

    /// <summary>
    /// Gets the permission to manage AI profile templates.
    /// </summary>
    public static readonly Permission ManageAIProfileTemplates = new("ManageAIProfileTemplates", LocalizationSource.Create("Manage AI profile templates", typeof(AIPermissions)));

    /// <summary>
    /// Gets the permission to manage AI personas, the reusable characters AI profiles and chat interactions link to.
    /// </summary>
    public static readonly Permission ManageAIPersonas = new("ManageAIPersonas", LocalizationSource.Create("Manage AI personas", typeof(AIPermissions)));

    /// <summary>
    /// Gets the permission to manage AI quality: simulation tests, QA cohorts, the QA dashboard and alert rules.
    /// </summary>
    public static readonly Permission ManageAIQuality = new("ManageAIQuality", LocalizationSource.Create("Manage AI tests, QA cohorts and alert rules", typeof(AIPermissions)));

    /// <summary>
    /// Gets the permission to manage the webhooks that receive AI and contact center events, and read what was sent.
    /// </summary>
    public static readonly Permission ManageAIWebhooks = new("ManageAIWebhooks", LocalizationSource.Create("Manage AI webhooks", typeof(AIPermissions)));

    /// <summary>
    /// Gets the permission to manage the API keys that call the AI API. A key acts with the permissions of its roles, so
    /// this permission is security-critical.
    /// </summary>
    public static readonly Permission ManageAIApiKeys = new("ManageAIApiKeys", LocalizationSource.Create("Manage AI API keys", typeof(AIPermissions)), [], isSecurityCritical: true);

    /// <summary>
    /// Gets the permission to manage AI deployments.
    /// </summary>
    public static readonly Permission ManageAIDeployments = new("ManageAIDeployments", LocalizationSource.Create("Manage AI deployments", typeof(AIPermissions)));

    /// <summary>
    /// Gets the permission to manage AI tool instances that were created by other users.
    /// </summary>
    public static readonly Permission ManageAIToolInstancesCreatedByOthers = new("ManageAIToolInstancesCreatedByOthers", LocalizationSource.Create("Manage AI tool instances created by others", typeof(AIPermissions)));

    /// <summary>
    /// Gets the permission to manage AI tool instances. This permission is implied by
    /// <see cref="ManageAIToolInstancesCreatedByOthers"/>, so callers only ever need to check this one to
    /// determine whether the user may reach the tool instance management surface.
    /// </summary>
    public static readonly Permission ManageAIToolInstances = new("ManageAIToolInstances", LocalizationSource.Create("Manage AI tool instances", typeof(AIPermissions)), [ManageAIToolInstancesCreatedByOthers]);

    /// <summary>
    /// Gets the permission to manage AI data sources.
    /// </summary>
    public static readonly Permission ManageAIDataSources = new("ManageAIDataSources", LocalizationSource.Create("Manage AI data sources", typeof(AIPermissions)));

    /// <summary>
    /// Gets the permission to query any AI profile.
    /// </summary>
    public static readonly Permission QueryAnyAIProfile = new("QueryAnyAIProfile", LocalizationSource.Create("Query any AI profile", typeof(AIPermissions)));

    /// <summary>
    /// Gets the permission to delete a chat session.
    /// </summary>
    public static readonly Permission DeleteChatSession = new("DeleteChatSession", LocalizationSource.Create("Delete chat session", typeof(AIPermissions)));

    /// <summary>
    /// Gets the permission to delete all chat sessions.
    /// </summary>
    public static readonly Permission DeleteAllChatSessions = new("DeleteAllChatSessions", LocalizationSource.Create("Delete all chat sessions", typeof(AIPermissions)));

    /// <summary>
    /// Gets the permission to manage chat interaction settings.
    /// </summary>
    public static readonly Permission ManageChatInteractionSettings = new("ManageChatInteractionSettings", LocalizationSource.Create("Manage chat interaction settings", typeof(AIPermissions)));

    /// <summary>
    /// Gets the permission to list chat interactions for others.
    /// </summary>
    public static readonly Permission ListChatInteractionsForOthers = new("ListChatInteractionsForOthers", LocalizationSource.Create("List chat interactions for others", typeof(AIPermissions)));

    /// <summary>
    /// Gets the permission to list chat interactions.
    /// </summary>
    public static readonly Permission ListChatInteractions = new("ListChatInteractions", LocalizationSource.Create("List chat interactions", typeof(AIPermissions)), [ListChatInteractionsForOthers]);

    /// <summary>
    /// Gets the permission to edit any chat interactions.
    /// </summary>
    public static readonly Permission EditChatInteractions = new("EditChatInteractions", LocalizationSource.Create("Edit any chat interactions", typeof(AIPermissions)));

    /// <summary>
    /// Gets the permission to edit own chat interactions.
    /// </summary>
    public static readonly Permission EditOwnChatInteractions = new("EditOwnChatInteractions", LocalizationSource.Create("Edit own chat interactions", typeof(AIPermissions)), [EditChatInteractions]);

    /// <summary>
    /// Gets the permission to delete a chat interaction.
    /// </summary>
    public static readonly Permission DeleteChatInteraction = new("DeleteChatInteraction", LocalizationSource.Create("Delete chat interaction", typeof(AIPermissions)));

    /// <summary>
    /// Gets the permission to delete own chat interactions.
    /// </summary>
    public static readonly Permission DeleteOwnChatInteraction = new("DeleteOwnChatInteraction", LocalizationSource.Create("Delete own chat interaction", typeof(AIPermissions)), [DeleteChatInteraction]);

    /// <summary>
    /// Gets the permission to clear AI memory for any user.
    /// </summary>
    public static readonly Permission ClearAIMemoryForOthers = new("ClearAIMemoryForOthers", LocalizationSource.Create("Clear AI memory for other users", typeof(AIPermissions)));

    /// <summary>
    /// Gets the permission to clear AI memory.
    /// </summary>
    public static readonly Permission ClearAIMemory = new("ClearAIMemory", LocalizationSource.Create("Clear AI memory", typeof(AIPermissions)), [ClearAIMemoryForOthers]);

    /// <summary>
    /// Gets the permission to view AI chat analytics. Kept here so the AI agent's metrics tool can require it.
    /// </summary>
    public static readonly Permission ViewChatAnalytics = new("ViewChatAnalytics", LocalizationSource.Create("View AI Chat Analytics", typeof(AIPermissions)));

    /// <summary>
    /// Gets the security-critical permission to access any AI tool.
    /// </summary>
    public static readonly Permission AccessAnyAITool = new("AccessAnyAITool", LocalizationSource.Create("Access any AI tool", typeof(AIPermissions)), [], isSecurityCritical: true);

    /// <summary>
    /// Gets the permission to access an AI tool.
    /// </summary>
    public static readonly Permission AccessAITool = new("AccessAITool", LocalizationSource.Create("Access AI tool", typeof(AIPermissions)), [AccessAnyAITool]);

    private static readonly Permission _queryAIProfileTemplate = new("QueryAIProfile_{0}", LocalizationSource.Create("Query AI profile - {0}", typeof(AIPermissions)), [QueryAnyAIProfile]);

    private static readonly Permission _accessAIToolTemplate = new("AccessAITool_{0}", LocalizationSource.Create("Access AI tool - {0}", typeof(AIPermissions)), [AccessAnyAITool]);

    /// <summary>
    /// Gets the security-critical permission to use every AI agent. Agents change the site with their tools, so a role
    /// that may chat with an assistant gets none of its agents without this or the agent's own permission.
    /// </summary>
    public static readonly Permission AccessAnyAIAgent = new("AccessAnyAIAgent", LocalizationSource.Create("Access any AI agent", typeof(AIPermissions)), [], isSecurityCritical: true);

    /// <summary>
    /// Gets the permission to use an AI agent, checked with the agent's name as the resource. It maps to the agent's own
    /// permission from <see cref="CreateAIAgentPermission(string, string)"/>.
    /// </summary>
    public static readonly Permission AccessAIAgent = new("AccessAIAgent", LocalizationSource.Create("Access AI agent", typeof(AIPermissions)), [AccessAnyAIAgent]);

    private static readonly Permission _accessAIAgentTemplate = new("AccessAIAgent_{0}", LocalizationSource.Create("Access AI agent - {0}", typeof(AIPermissions)), [AccessAnyAIAgent]);

    /// <summary>
    /// Generates a permission dynamically for a content type.
    /// </summary>
    public static Permission CreateProfilePermission(string profileName)
    {
        ArgumentException.ThrowIfNullOrEmpty(profileName);

        // The description is the template's text with a name filled in at run time, so it cannot be extracted.
#pragma warning disable OCLOC103 // The value of the localization source is not a compile-time constant
        return new Permission(
            string.Format(CultureInfo.InvariantCulture, _queryAIProfileTemplate.Name, profileName),
            LocalizationSource.Create(string.Format(CultureInfo.CurrentCulture, _queryAIProfileTemplate.Description?.Value, profileName), typeof(AIPermissions)),
            _queryAIProfileTemplate.ImpliedBy ?? []);
#pragma warning restore OCLOC103
    }

    /// <summary>
    /// Generates the permission to use one AI agent.
    /// </summary>
    /// <param name="agentName">The technical name of the agent, which names the permission.</param>
    /// <param name="displayText">The name people see, used in the permission's description; the technical name when empty.</param>
    public static Permission CreateAIAgentPermission(string agentName, string displayText = null)
    {
        ArgumentException.ThrowIfNullOrEmpty(agentName);

        // The description is the template's text with a name filled in at run time, so it cannot be extracted.
#pragma warning disable OCLOC103 // The value of the localization source is not a compile-time constant
        return new Permission(
            string.Format(CultureInfo.InvariantCulture, _accessAIAgentTemplate.Name, agentName),
            LocalizationSource.Create(string.Format(CultureInfo.InvariantCulture, _accessAIAgentTemplate.Description?.Value, string.IsNullOrWhiteSpace(displayText) ? agentName : displayText), typeof(AIPermissions)),
            _accessAIAgentTemplate.ImpliedBy ?? []);
#pragma warning restore OCLOC103
    }

    /// <summary>
    /// Generates a permission dynamically for an AI tool.
    /// </summary>
    public static Permission CreateAIToolPermission(string toolName)
    {
        ArgumentException.ThrowIfNullOrEmpty(toolName);

        // The description is the template's text with a name filled in at run time, so it cannot be extracted.
#pragma warning disable OCLOC103 // The value of the localization source is not a compile-time constant
        return new Permission(
            string.Format(CultureInfo.InvariantCulture, _accessAIToolTemplate.Name, toolName),
            LocalizationSource.Create(string.Format(CultureInfo.CurrentCulture, _accessAIToolTemplate.Description?.Value, toolName), typeof(AIPermissions)),
            _accessAIToolTemplate.ImpliedBy ?? []);
#pragma warning restore OCLOC103
    }
}
