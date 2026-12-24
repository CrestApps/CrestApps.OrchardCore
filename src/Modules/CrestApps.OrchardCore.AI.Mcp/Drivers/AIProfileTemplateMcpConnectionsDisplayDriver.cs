using CrestApps.Core;
using CrestApps.Core.AI;
using CrestApps.Core.AI.Mcp.Models;
using CrestApps.Core.AI.Models;
using CrestApps.Core.Services;
using CrestApps.OrchardCore.AI.Mcp.ViewModels;
using Microsoft.Extensions.Localization;
using OrchardCore.DisplayManagement.Handlers;
using OrchardCore.DisplayManagement.Views;
using OrchardCore.Localization;

namespace CrestApps.OrchardCore.AI.Mcp.Drivers;

internal sealed class AIProfileTemplateMcpConnectionsDisplayDriver : DisplayDriver<AIProfileTemplate>
{
    private static readonly LocalizationSource _capabilitiesSource = LocalizationSource.Create<AIProfileTemplateMcpConnectionsDisplayDriver>("Capabilities");
    private static readonly LocalizationSource _mCPConnectionsSource = LocalizationSource.Create<AIProfileTemplateMcpConnectionsDisplayDriver>("MCP connections");

    private readonly ICatalog<McpConnection> _store;

    internal readonly IStringLocalizer S;

    /// <summary>
    /// Initializes a new instance of the <see cref="AIProfileTemplateMcpConnectionsDisplayDriver"/> class.
    /// </summary>
    /// <param name="store">The store.</param>
    /// <param name="stringLocalizer">The string localizer.</param>
    public AIProfileTemplateMcpConnectionsDisplayDriver(
        ICatalog<McpConnection> store,
        IStringLocalizer<AIProfileTemplateMcpConnectionsDisplayDriver> stringLocalizer)
    {
        _store = store;
        S = stringLocalizer;
    }

    public override async Task<IDisplayResult> EditAsync(AIProfileTemplate template, BuildEditorContext context)
    {
        var connections = await _store.GetAllAsync();

        if (connections.Count == 0)
        {
            return null;
        }

        return Initialize<EditProfileMcpConnectionsViewModel>("EditProfileMcpConnection_Edit", model =>
        {
            var mcpMetadata = template.GetOrCreate<AIProfileMcpMetadata>();

            model.Connections = connections
            .Select(entry => new ToolEntry
            {
                ItemId = entry.ItemId,
                DisplayText = entry.DisplayText,
                IsSelected = mcpMetadata.ConnectionIds?.Contains(entry.ItemId) ?? false,
            }).OrderBy(entry => entry.DisplayText)
        .ToArray();
        }).Location(l => l.Zone("Content", "3").Tab(_capabilitiesSource, "8").Card(_mCPConnectionsSource, "20"))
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

        var model = new EditProfileMcpConnectionsViewModel();

        await context.Updater.TryUpdateModelAsync(model, Prefix);

        var ids = model.Connections?.Where(x => x.IsSelected).Select(x => x.ItemId).ToArray();

        var metadata = new AIProfileMcpMetadata();

        if (ids is null || ids.Length == 0)
        {
            metadata.ConnectionIds = [];
        }
        else
        {
            metadata.ConnectionIds = connections.Select(x => x.ItemId)
                .Intersect(ids)
                .ToArray();
        }

        template.Put(metadata);

        return await EditAsync(template, context);
    }
}
