using CrestApps.Core.AI.Connections;
using CrestApps.Core.AI.Mcp.Models;
using CrestApps.Core.AI.Models;
using CrestApps.Core.Services;
using CrestApps.OrchardCore.AI.Core.Services;
using CrestApps.OrchardCore.AI.Mcp.ViewModels;
using Microsoft.Extensions.Localization;
using OrchardCore.DisplayManagement.Handlers;
using OrchardCore.DisplayManagement.Views;
using OrchardCore.Localization;

namespace CrestApps.OrchardCore.AI.Mcp.Drivers;

internal sealed class ChatInteractionMcpConnectionsDisplayDriver : DisplayDriver<ChatInteraction>
{
    private static readonly LocalizationSource _capabilitiesSource = LocalizationSource.Create<ChatInteractionMcpConnectionsDisplayDriver>("Capabilities");
    private static readonly LocalizationSource _mCPConnectionsSource = LocalizationSource.Create<ChatInteractionMcpConnectionsDisplayDriver>("MCP connections");

    private readonly ICatalog<McpConnection> _store;
    private readonly IEnumerable<IAIConnectionSelectionFilter> _connectionFilters;

    internal readonly IStringLocalizer S;

    /// <summary>
    /// Initializes a new instance of the <see cref="ChatInteractionMcpConnectionsDisplayDriver"/> class.
    /// </summary>
    /// <param name="store">The store.</param>
    /// <param name="connectionFilters">The filters that keep the connections the user may use.</param>
    /// <param name="stringLocalizer">The string localizer.</param>
    public ChatInteractionMcpConnectionsDisplayDriver(
        ICatalog<McpConnection> store,
        IEnumerable<IAIConnectionSelectionFilter> connectionFilters,
        IStringLocalizer<ChatInteractionMcpConnectionsDisplayDriver> stringLocalizer)
    {
        _store = store;
        _connectionFilters = connectionFilters;
        S = stringLocalizer;
    }

    public override async Task<IDisplayResult> EditAsync(ChatInteraction interaction, BuildEditorContext context)
    {
        var entries = await AIConnectionPicker.GetEntriesAsync(
            _connectionFilters,
            AIConnectionSelectionTypes.Mcp,
            await _store.GetAllAsync(),
            interaction.McpConnectionIds);

        if (entries.Length == 0)
        {
            return null;
        }

        return Initialize<ChatInteractionMcpConnectionsViewModel>("ChatInteractionMcpConnections_Edit", model => model.Connections = entries)
            .Location(l => l.Zone("Parameters", "3").Tab(_capabilitiesSource, "5").Card(_mCPConnectionsSource, "20"));
    }

    public override async Task<IDisplayResult> UpdateAsync(ChatInteraction interaction, UpdateEditorContext context)
    {
        var connections = await _store.GetAllAsync();

        if (connections.Count == 0)
        {
            return null;
        }

        var model = new ChatInteractionMcpConnectionsViewModel();

        await context.Updater.TryUpdateModelAsync(model, Prefix);

        interaction.McpConnectionIds = [.. await AIConnectionPicker.ApplyAsync(
            _connectionFilters,
            AIConnectionSelectionTypes.Mcp,
            connections,
            interaction.McpConnectionIds,
            model.Connections)];

        return await EditAsync(interaction, context);
    }
}
