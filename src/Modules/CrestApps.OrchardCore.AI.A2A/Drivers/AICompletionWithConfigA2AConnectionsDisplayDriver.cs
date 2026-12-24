using CrestApps.Core.AI.A2A.Models;
using CrestApps.Core.AI.Connections;
using CrestApps.Core.AI.Models;
using CrestApps.Core.Services;
using CrestApps.OrchardCore.AI.A2A.ViewModels;
using CrestApps.OrchardCore.AI.Core.Services;
using CrestApps.OrchardCore.AI.Core.Workflows;
using Microsoft.Extensions.Localization;
using OrchardCore.DisplayManagement.Handlers;
using OrchardCore.DisplayManagement.Views;
using OrchardCore.Localization;
using OrchardCore.Workflows.Activities;

namespace CrestApps.OrchardCore.AI.A2A.Drivers;

/// <summary>
/// Contributes the A2A connections selection to the <see cref="AICompletionWithConfigTask"/>
/// workflow activity Capabilities tab.
/// </summary>
public sealed class AICompletionWithConfigA2AConnectionsDisplayDriver : DisplayDriver<IActivity, AICompletionWithConfigTask>
{
    private static readonly LocalizationSource _capabilitiesSource = LocalizationSource.Create<AICompletionWithConfigA2AConnectionsDisplayDriver>("Capabilities");
    private static readonly LocalizationSource _a2AConnectionsSource = LocalizationSource.Create<AICompletionWithConfigA2AConnectionsDisplayDriver>("A2A connections");

    private readonly ICatalog<A2AConnection> _store;
    private readonly IEnumerable<IAIConnectionSelectionFilter> _connectionFilters;

    internal readonly IStringLocalizer S;

    /// <summary>
    /// Initializes a new instance of the <see cref="AICompletionWithConfigA2AConnectionsDisplayDriver"/> class.
    /// </summary>
    /// <param name="store">The A2A connection store.</param>
    /// <param name="connectionFilters">The filters that keep the connections the user may use.</param>
    /// <param name="stringLocalizer">The string localizer for this driver.</param>
    public AICompletionWithConfigA2AConnectionsDisplayDriver(
        ICatalog<A2AConnection> store,
        IEnumerable<IAIConnectionSelectionFilter> connectionFilters,
        IStringLocalizer<AICompletionWithConfigA2AConnectionsDisplayDriver> stringLocalizer)
    {
        _store = store;
        _connectionFilters = connectionFilters;
        S = stringLocalizer;
    }

    public override async Task<IDisplayResult> EditAsync(AICompletionWithConfigTask activity, BuildEditorContext context)
    {
        var entries = await AIConnectionPicker.GetEntriesAsync(
            _connectionFilters,
            AIConnectionSelectionTypes.A2A,
            await _store.GetAllAsync(),
            activity.Interaction.A2AConnectionIds);

        if (entries.Length == 0)
        {
            return null;
        }

        return Initialize<ChatInteractionA2AConnectionsViewModel>("ChatInteractionA2AConnections_Edit", model => model.A2AConnections = entries)
            .Location(l => l.Zone("Content", "3").Tab(_capabilitiesSource, "3").Card(_a2AConnectionsSource, "30"));
    }

    public override async Task<IDisplayResult> UpdateAsync(AICompletionWithConfigTask activity, UpdateEditorContext context)
    {
        var connections = await _store.GetAllAsync();

        if (connections.Count == 0)
        {
            return null;
        }

        var model = new ChatInteractionA2AConnectionsViewModel();

        await context.Updater.TryUpdateModelAsync(model, Prefix);

        var interaction = activity.Interaction;

        interaction.A2AConnectionIds = [.. await AIConnectionPicker.ApplyAsync(
            _connectionFilters,
            AIConnectionSelectionTypes.A2A,
            connections,
            interaction.A2AConnectionIds,
            model.A2AConnections)];

        activity.Interaction = interaction;

        return await EditAsync(activity, context);
    }
}
