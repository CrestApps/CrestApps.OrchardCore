using CrestApps.Core.AI.Agents;
using CrestApps.OrchardCore.AI.Agent.Connections;
using CrestApps.OrchardCore.AI.Agent.McpServer;
using CrestApps.OrchardCore.AI.Agent.Settings;
using CrestApps.OrchardCore.AI.Agent.ToolInstances;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.Localization;
using OrchardCore.Modules;

namespace CrestApps.OrchardCore.AI.Agent.Agents;

/// <summary>
/// Adds the AI Integrations Agent. It carries the tools for AI tool instances, MCP connections, the prompts and
/// resources of the site's MCP server, and A2A connections, each while its feature is on; with none of them on, the
/// agent is not listed.
/// </summary>
public sealed class AIIntegrationsAgentStartup : StartupBase
{
    /// <summary>
    /// The name of the agent.
    /// </summary>
    public const string AgentName = "ai-integrations-agent";

    internal readonly IStringLocalizer S;

    /// <summary>
    /// Initializes a new instance of the <see cref="AIIntegrationsAgentStartup"/> class.
    /// </summary>
    /// <param name="stringLocalizer">The string localizer.</param>
    public AIIntegrationsAgentStartup(IStringLocalizer<AIIntegrationsAgentStartup> stringLocalizer)
    {
        S = stringLocalizer;
    }

    /// <inheritdoc/>
    public override void ConfigureServices(IServiceCollection services)
    {
        services.AddAIAgent(AgentName, agent =>
        {
            agent.DisplayText = S["AI Integrations Agent"];
            agent.Description = S["Works with the AI's links to other systems: lists, creates, edits and deletes AI tool instances, MCP connections to other MCP servers and A2A connections to remote agents, and lists, creates, edits and deletes the prompts and resources the site's own MCP server offers. Hand it any job about tool instances, MCP, the MCP server, MCP prompts or resources, or Agent-to-Agent (A2A) connections. Pass the names or ids, the endpoint addresses and the settings the user gave."];
            agent.Instructions = """
                You work with AI tool instances, MCP connections, the site's MCP server and A2A connections.
                - List first with listAIToolInstances, listMcpConnections, listA2AConnections, listMcpPrompts or listMcpResources, and change or delete by the ids they return.
                - Before you create a tool instance, call listAIToolInstances with includeSources to see the sources and the settings each one takes. Before you create an MCP resource, call listMcpResources with includeTypes.
                - Tool instances and MCP and A2A connections call outside addresses, and MCP resources let MCP clients read the site's files, media or content. Use exactly the address and the scope the job gives, and repeat them in your report.
                - Credentials are never taken. Say that a person enters passwords, keys and tokens on the admin page, where local (stdio) MCP connections and FTP, SFTP and file resources are also made.
                - You don't attach any of these to a profile: tool instances are attached with the profile's capabilities, and MCP and A2A connections on the profile's page.
                - For NLWeb and the other AI integration settings, find the group with listSiteSettingsGroups, read it with getSiteSettings, and send only the fields to change to updateSiteSettings. The MCP server and WebMCP settings can't be changed from a chat; say so when a job asks.
                """;

            agent.AddTools(
                ListAIToolInstancesTool.TheName,
                SaveAIToolInstanceTool.TheName,
                DeleteAIToolInstanceTool.TheName,
                ListMcpConnectionsTool.TheName,
                SaveMcpConnectionTool.TheName,
                DeleteMcpConnectionTool.TheName,
                ListMcpPromptsTool.TheName,
                SaveMcpPromptTool.TheName,
                DeleteMcpPromptTool.TheName,
                ListMcpResourcesTool.TheName,
                SaveMcpResourceTool.TheName,
                DeleteMcpResourceTool.TheName,
                ListA2AConnectionsTool.TheName,
                SaveA2AConnectionTool.TheName,
                DeleteA2AConnectionTool.TheName);

            agent.AddSupportingTools(
                ListSiteSettingsGroupsTool.TheName,
                GetSiteSettingsTool.TheName,
                UpdateSiteSettingsTool.TheName);
        });
    }
}
