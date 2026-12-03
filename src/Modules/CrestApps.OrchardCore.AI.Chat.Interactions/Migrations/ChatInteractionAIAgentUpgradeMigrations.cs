using System.Text.Json;
using CrestApps.Core.AI.Models;
using CrestApps.Core.Services;
using CrestApps.OrchardCore.AI.Core;
using OrchardCore.Data.Migration;
using OrchardCore.Environment.Shell;

namespace CrestApps.OrchardCore.AI.Chat.Interactions.Migrations;

/// <summary>
/// Turns on the Orchard Core AI Agent feature once, on a site upgraded while a chat interaction used AI tools that needed
/// only the AI feature before and now need AI Agent too (<see cref="AIAgentUpgradeTools"/>). It runs after the chat
/// interaction tables exist, so a site that turns on Chat Interactions later has no chats yet and keeps AI Agent as it is.
/// The AI feature checks the profiles and tool lists the same way.
/// </summary>
internal sealed class ChatInteractionAIAgentUpgradeMigrations : DataMigration
{
    private readonly ShellSettings _shellSettings;
    private readonly IShellFeaturesManager _shellFeaturesManager;
    private readonly ICatalog<ChatInteraction> _interactions;

    /// <summary>
    /// Initializes a new instance of the <see cref="ChatInteractionAIAgentUpgradeMigrations"/> class.
    /// </summary>
    /// <param name="shellSettings">The shell settings.</param>
    /// <param name="shellFeaturesManager">The shell features manager.</param>
    /// <param name="interactions">The chat interactions.</param>
    public ChatInteractionAIAgentUpgradeMigrations(
        ShellSettings shellSettings,
        IShellFeaturesManager shellFeaturesManager,
        ICatalog<ChatInteraction> interactions)
    {
        _shellSettings = shellSettings;
        _shellFeaturesManager = shellFeaturesManager;
        _interactions = interactions;
    }

    /// <summary>
    /// Turns AI Agent on when a chat interaction used the tools and it is off.
    /// </summary>
    public async Task<int> CreateAsync()
    {
        if (!await FeatureUpgradeMigrations.NeedsEnablingAsync(_shellSettings, _shellFeaturesManager, AIFeatureIds.Agent) ||
            !await UsesTheToolsAsync(_interactions))
        {
            return 1;
        }

        return await FeatureUpgradeMigrations.EnableFeatureAsync(_shellSettings, _shellFeaturesManager, AIFeatureIds.Agent);
    }

    /// <summary>
    /// Whether a chat interaction names one of the tools.
    /// </summary>
    /// <param name="interactions">The chat interactions.</param>
    /// <returns><see langword="true"/> when a chat interaction used one of the tools.</returns>
    internal static async Task<bool> UsesTheToolsAsync(ICatalog<ChatInteraction> interactions)
    {
        foreach (var interaction in await interactions.GetAllAsync())
        {
            if (AIAgentUpgradeTools.AnyIn(interaction.ToolNames) || AIAgentUpgradeTools.AnyIn(JsonSerializer.SerializeToNode(interaction.Properties)))
            {
                return true;
            }
        }

        return false;
    }
}
