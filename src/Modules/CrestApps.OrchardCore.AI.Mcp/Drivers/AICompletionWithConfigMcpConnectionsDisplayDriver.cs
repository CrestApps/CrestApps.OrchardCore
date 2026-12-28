using CrestApps.Core.AI.Connections;
using CrestApps.Core.AI.Mcp.Models;
using CrestApps.Core.AI.Models;
using CrestApps.Core.Services;
using CrestApps.OrchardCore.AI.Core.Services;
using CrestApps.OrchardCore.AI.Core.Workflows;
using CrestApps.OrchardCore.AI.Mcp.ViewModels;
using Microsoft.Extensions.Localization;
using OrchardCore.DisplayManagement.Handlers;
using OrchardCore.DisplayManagement.Views;
using OrchardCore.Localization;
using OrchardCore.Workflows.Activities;

namespace CrestApps.OrchardCore.AI.Mcp.Drivers;

/// <summary>
/// Contributes the MCP connections selection to the <see cref="AICompletionWithConfigTask"/>
/// workflow activity Capabilities tab.
/// </summary>
public sealed class AICompletionWithConfigMcpConnectionsDisplayDriver : DisplayDriver<IActivity, AICompletionWithConfigTask>
{
    private static readonly LocalizationSource _capabilitiesSource = LocalizationSource.Create<AICompletionWithConfigMcpConnectionsDisplayDriver>("Capabilities");
    private static readonly LocalizationSource _mCPConnectionsSource = LocalizationSource.Create<AICompletionWithConfigMcpConnectionsDisplayDriver>("MCP connections");

    private readonly ICatalog<McpConnection> _store;
    private readonly IEnumerable<IAIConnectionSelectionFilter> _connectionFilters;

    internal readonly IStringLocalizer S;

    /// <summary>
    /// Initializes a new instance of the <see cref="AICompletionWithConfigMcpConnectionsDisplayDriver"/> class.
    /// </summary>
    /// <param name="store">The MCP connection store.</param>
    /// <param name="connectionFilters">The filters that keep the connections the user may use.</param>
    /// <param name="stringLocalizer">The string localizer for this driver.</param>
    public AICompletionWithConfigMcpConnectionsDisplayDriver(
        ICatalog<McpConnection> store,
        IEnumerable<IAIConnectionSelectionFilter> connectionFilters,
        IStringLocalizer<AICompletionWithConfigMcpConnectionsDisplayDriver> stringLocalizer)
    {
        _store = store;
        _connectionFilters = connectionFilters;
        S = stringLocalizer;
    }

    public override async Task<IDisplayResult> EditAsync(AICompletionWithConfigTask activity, BuildEditorContext context)
    {
        var entries = await AIConnectionPicker.GetEntriesAsync(
            _connectionFilters,
            AIConnectionSelectionTypes.Mcp,
            await _store.GetAllAsync(),
            activity.Interaction.McpConnectionIds);

        if (entries.Length == 0)
        {
            return null;
        }

        return Initialize<ChatInteractionMcpConnectionsViewModel>("ChatInteractionMcpConnections_Edit", model => model.Connections = entries)
            .Location(l => l.Zone("Content", "2").Tab(_capabilitiesSource, "3").Card(_mCPConnectionsSource, "20"));
    }

    public override async Task<IDisplayResult> UpdateAsync(AICompletionWithConfigTask activity, UpdateEditorContext context)
    {
        var connections = await _store.GetAllAsync();

        if (connections.Count == 0)
        {
            return null;
        }

        var model = new ChatInteractionMcpConnectionsViewModel();

        await context.Updater.TryUpdateModelAsync(model, Prefix);

        var interaction = activity.Interaction;

        interaction.McpConnectionIds = [.. await AIConnectionPicker.ApplyAsync(
            _connectionFilters,
            AIConnectionSelectionTypes.Mcp,
            connections,
            interaction.McpConnectionIds,
            model.Connections)];

        activity.Interaction = interaction;

        return await EditAsync(activity, context);
    }
}
