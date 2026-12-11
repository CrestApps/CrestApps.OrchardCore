using CrestApps.Core.AI;
using CrestApps.OrchardCore.AI.Agent.Widgets;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.Localization;
using OrchardCore.Modules;

namespace CrestApps.OrchardCore.AI.Agent;

/// <summary>
/// Registers the layer and widget tools when Layers and Deployment are on (issue 1412, O7). Layers are read and saved
/// through Orchard Core's Layers deployment and recipe steps; widgets are content items with their layer metadata.
/// </summary>
[RequireFeatures(OrchardCoreFeatureIds.Layers, OrchardCoreFeatureIds.Deployment)]
public sealed class LayersToolsStartup : StartupBase
{
    internal readonly IStringLocalizer S;

    /// <summary>
    /// Initializes a new instance of the <see cref="LayersToolsStartup"/> class.
    /// </summary>
    /// <param name="stringLocalizer">The string localizer.</param>
    public LayersToolsStartup(IStringLocalizer<LayersToolsStartup> stringLocalizer)
    {
        S = stringLocalizer;
    }

    /// <inheritdoc/>
    public override void ConfigureServices(IServiceCollection services)
    {
        services.AddCoreAITool<ListLayersTool>(ListLayersTool.TheName)
            .WithTitle(S["List Layers"])
            .WithDescription(S["Lists the layers with their rules (conditions) and the widgets on each layer, by zone and position, with the widget types that can be added."])
            .WithCategory(S["Widgets"])
            .Selectable();

        services.AddCoreAITool<SaveLayerTool>(SaveLayerTool.TheName)
            .WithTitle(S["Save Layer"])
            .WithDescription(S["Creates or changes a layer and its rule (the conditions that decide on which pages its widgets show). Conditions given replace the rule's conditions."])
            .WithCategory(S["Widgets"])
            .AsWrite()
            .RequireApproval()
            .Selectable();

        services.AddCoreAITool<SaveLayerWidgetTool>(SaveLayerWidgetTool.TheName)
            .WithTitle(S["Save Layer Widget"])
            .WithDescription(S["Adds a widget to a layer, in a zone at a position, or changes one: its layer, zone, position, title and parts. It is published unless isDraft is set."])
            .WithCategory(S["Widgets"])
            .AsWrite()
            .RequireApproval()
            .Selectable();

        services.AddCoreAITool<MoveLayerWidgetTool>(MoveLayerWidgetTool.TheName)
            .WithTitle(S["Move Layer Widget"])
            .WithDescription(S["Moves a widget to another zone or position on its layer."])
            .WithCategory(S["Widgets"])
            .AsWrite()
            .Selectable();
    }
}
