using CrestApps.Core;
using CrestApps.Core.AI;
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

internal sealed class AIProfileTemplateA2AConnectionsDisplayDriver : DisplayDriver<AIProfileTemplate>
{
    private static readonly LocalizationSource _capabilitiesSource = LocalizationSource.Create<AIProfileTemplateA2AConnectionsDisplayDriver>("Capabilities");
    private static readonly LocalizationSource _a2AConnectionsSource = LocalizationSource.Create<AIProfileTemplateA2AConnectionsDisplayDriver>("A2A connections");

    private readonly ICatalog<A2AConnection> _store;
    private readonly IEnumerable<IAIConnectionSelectionFilter> _connectionFilters;

    internal readonly IStringLocalizer S;

    /// <summary>
    /// Initializes a new instance of the <see cref="AIProfileTemplateA2AConnectionsDisplayDriver"/> class.
    /// </summary>
    /// <param name="store">The store.</param>
    /// <param name="connectionFilters">The filters that keep the connections the user may use.</param>
    /// <param name="stringLocalizer">The string localizer.</param>
    public AIProfileTemplateA2AConnectionsDisplayDriver(
        ICatalog<A2AConnection> store,
        IEnumerable<IAIConnectionSelectionFilter> connectionFilters,
        IStringLocalizer<AIProfileTemplateA2AConnectionsDisplayDriver> stringLocalizer)
    {
        _store = store;
        _connectionFilters = connectionFilters;
        S = stringLocalizer;
    }

    public override async Task<IDisplayResult> EditAsync(AIProfileTemplate template, BuildEditorContext context)
    {
        var entries = await AIConnectionPicker.GetEntriesAsync(
            _connectionFilters,
            AIConnectionSelectionTypes.A2A,
            await _store.GetAllAsync(),
            template.GetOrCreate<AIProfileA2AMetadata>().ConnectionIds);

        if (entries.Length == 0)
        {
            return null;
        }

        return Initialize<EditProfileA2AConnectionsViewModel>("EditProfileA2AConnection_Edit", model => model.A2AConnections = entries)
            .Location(l => l.Zone("Content", "4").Tab(_capabilitiesSource, "8").Card(_a2AConnectionsSource, "30"))
            .RenderWhen(() => Task.FromResult(template.Source == AITemplateSources.Profile));
    }

    public override async Task<IDisplayResult> UpdateAsync(AIProfileTemplate template, UpdateEditorContext context)
    {
        if (template.Source != AITemplateSources.Profile)
        {
            return null;
        }

        var connections = await _store.GetAllAsync();

        if (connections.Count == 0)
        {
            return null;
        }

        var model = new EditProfileA2AConnectionsViewModel();

        await context.Updater.TryUpdateModelAsync(model, Prefix);

        var metadata = new AIProfileA2AMetadata
        {
            ConnectionIds = await AIConnectionPicker.ApplyAsync(
                _connectionFilters,
                AIConnectionSelectionTypes.A2A,
                connections,
                template.GetOrCreate<AIProfileA2AMetadata>().ConnectionIds,
                model.A2AConnections),
        };

        template.Put(metadata);

        return await EditAsync(template, context);
    }
}
