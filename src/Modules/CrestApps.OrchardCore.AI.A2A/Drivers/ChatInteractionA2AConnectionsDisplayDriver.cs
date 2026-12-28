using CrestApps.Core.AI.A2A.Models;
using CrestApps.Core.AI.Connections;
using CrestApps.Core.AI.Models;
using CrestApps.Core.Services;
using CrestApps.OrchardCore.AI.A2A.ViewModels;
using CrestApps.OrchardCore.AI.Core.Services;
using Microsoft.Extensions.Localization;
using OrchardCore.DisplayManagement.Handlers;
using OrchardCore.DisplayManagement.Views;
using OrchardCore.Localization;

namespace CrestApps.OrchardCore.AI.A2A.Drivers;

internal sealed class ChatInteractionA2AConnectionsDisplayDriver : DisplayDriver<ChatInteraction>
{
    private static readonly LocalizationSource _capabilitiesSource = LocalizationSource.Create<ChatInteractionA2AConnectionsDisplayDriver>("Capabilities");
    private static readonly LocalizationSource _a2AConnectionsSource = LocalizationSource.Create<ChatInteractionA2AConnectionsDisplayDriver>("A2A connections");

    private readonly ICatalog<A2AConnection> _store;
    private readonly IEnumerable<IAIConnectionSelectionFilter> _connectionFilters;

    internal readonly IStringLocalizer S;

    /// <summary>
    /// Initializes a new instance of the <see cref="ChatInteractionA2AConnectionsDisplayDriver"/> class.
    /// </summary>
    /// <param name="store">The store.</param>
    /// <param name="connectionFilters">The filters that keep the connections the user may use.</param>
    /// <param name="stringLocalizer">The string localizer.</param>
    public ChatInteractionA2AConnectionsDisplayDriver(
        ICatalog<A2AConnection> store,
        IEnumerable<IAIConnectionSelectionFilter> connectionFilters,
        IStringLocalizer<ChatInteractionA2AConnectionsDisplayDriver> stringLocalizer)
    {
        _store = store;
        _connectionFilters = connectionFilters;
        S = stringLocalizer;
    }

    public override async Task<IDisplayResult> EditAsync(ChatInteraction interaction, BuildEditorContext context)
    {
        var entries = await AIConnectionPicker.GetEntriesAsync(
            _connectionFilters,
            AIConnectionSelectionTypes.A2A,
            await _store.GetAllAsync(),
            interaction.A2AConnectionIds);

        if (entries.Length == 0)
        {
            return null;
        }

        return Initialize<ChatInteractionA2AConnectionsViewModel>("ChatInteractionA2AConnections_Edit", model => model.A2AConnections = entries)
            .Location(l => l.Zone("Parameters", "4").Tab(_capabilitiesSource, "5").Card(_a2AConnectionsSource, "30"));
    }

    public override async Task<IDisplayResult> UpdateAsync(ChatInteraction interaction, UpdateEditorContext context)
    {
        var connections = await _store.GetAllAsync();

        if (connections.Count == 0)
        {
            return null;
        }

        var model = new ChatInteractionA2AConnectionsViewModel();

        await context.Updater.TryUpdateModelAsync(model, Prefix);

        interaction.A2AConnectionIds = [.. await AIConnectionPicker.ApplyAsync(
            _connectionFilters,
            AIConnectionSelectionTypes.A2A,
            connections,
            interaction.A2AConnectionIds,
            model.A2AConnections)];

        return await EditAsync(interaction, context);
    }
}
