using System.Text.Json;
using CrestApps.Core.AI.Models;
using CrestApps.Core.AI.Profiles;
using CrestApps.OrchardCore.AI.Core;
using Microsoft.Extensions.DependencyInjection;
using OrchardCore.Data.Migration;
using OrchardCore.Environment.Shell;
using OrchardCore.Settings;

namespace CrestApps.OrchardCore.AI.Migrations;

/// <summary>
/// Turns on the Orchard Core AI Agent feature once, on a site upgraded while it used AI tools that needed only the AI
/// feature before and now need AI Agent too (<see cref="AIAgentUpgradeTools"/>): a saved AI profile, or the MCP Server or
/// WebMCP tool list, names one of them. Chat Interactions checks its own chats the same way. It runs once per tenant,
/// after the AI feature's tables exist, so a site that turns on AI later has nothing stored yet, and one that turns on a
/// module later has run it already. The configuration is read through the starting tenant's own session, and AI Agent
/// is turned on after the request ends.
/// </summary>
internal sealed class AIAgentUpgradeMigrations : DataMigration
{
    private const string McpServerSettingsName = "McpServerSettings";
    private const string WebMcpSettingsName = "WebMcpSettings";
    private const string ToolsName = "Tools";

    private readonly ShellSettings _shellSettings;
    private readonly IShellFeaturesManager _shellFeaturesManager;
    private readonly IServiceProvider _serviceProvider;

    /// <summary>
    /// Initializes a new instance of the <see cref="AIAgentUpgradeMigrations"/> class.
    /// </summary>
    /// <param name="shellSettings">The shell settings.</param>
    /// <param name="shellFeaturesManager">The shell features manager.</param>
    /// <param name="serviceProvider">The tenant's services, for the stores of the features that are on.</param>
    public AIAgentUpgradeMigrations(
        ShellSettings shellSettings,
        IShellFeaturesManager shellFeaturesManager,
        IServiceProvider serviceProvider)
    {
        _shellSettings = shellSettings;
        _shellFeaturesManager = shellFeaturesManager;
        _serviceProvider = serviceProvider;
    }

    /// <summary>
    /// Turns AI Agent on when the site used the tools and it is off.
    /// </summary>
    public async Task<int> CreateAsync()
    {
        if (!await FeatureUpgradeMigrations.NeedsEnablingAsync(_shellSettings, _shellFeaturesManager, AIFeatureIds.Agent) ||
            !await UsesTheToolsAsync(_serviceProvider))
        {
            return 1;
        }

        return await FeatureUpgradeMigrations.EnableFeatureAsync(_shellSettings, _shellFeaturesManager, AIFeatureIds.Agent);
    }

    /// <summary>
    /// Whether the site's stored configuration names one of the tools: the tools or post-session tools of a saved AI
    /// profile, or the MCP Server or WebMCP tool list. The profiles a feature defines in code, and a tool list that exposes
    /// every tool, don't count.
    /// </summary>
    /// <param name="services">The tenant's services.</param>
    /// <returns><see langword="true"/> when the site used one of the tools.</returns>
    internal static async Task<bool> UsesTheToolsAsync(IServiceProvider services)
    {
        if (services.GetService<IAIProfileStore>() is { } profiles)
        {
            foreach (var profile in await profiles.GetAllAsync())
            {
                if (AIAgentUpgradeTools.AnyIn(JsonSerializer.SerializeToNode(profile.Properties)))
                {
                    return true;
                }
            }
        }

        if (services.GetService<ISiteService>() is { } siteService)
        {
            var site = await siteService.GetSiteSettingsAsync();

            if (AIAgentUpgradeTools.AnyIn(site.Properties[McpServerSettingsName]?[ToolsName]) ||
                AIAgentUpgradeTools.AnyIn(site.Properties[WebMcpSettingsName]?[ToolsName]))
            {
                return true;
            }
        }

        return false;
    }
}
