using CrestApps.Core.AI.Agents;
using CrestApps.OrchardCore.AI.Agent.Widgets;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.Localization;
using OrchardCore.Modules;

namespace CrestApps.OrchardCore.AI.Agent.Agents;

/// <summary>
/// Adds the Widgets Agent with the AI Agent feature (issue 1412, O7): layers and their rules, and the widgets on them.
/// Its tools join when the Layers feature is on.
/// </summary>
public sealed class WidgetsAgentStartup : StartupBase
{
    /// <summary>
    /// The name of the agent.
    /// </summary>
    public const string AgentName = "widgets-agent";

    internal readonly IStringLocalizer S;

    /// <summary>
    /// Initializes a new instance of the <see cref="WidgetsAgentStartup"/> class.
    /// </summary>
    /// <param name="stringLocalizer">The string localizer.</param>
    public WidgetsAgentStartup(IStringLocalizer<WidgetsAgentStartup> stringLocalizer)
    {
        S = stringLocalizer;
    }

    /// <inheritdoc/>
    public override void ConfigureServices(IServiceCollection services)
    {
        services.AddAIAgent(AgentName, agent =>
        {
            agent.DisplayText = S["Widgets Agent"];
            agent.Description = S["Works with the site's layers and widgets: lists the layers with their rules and the widgets in each zone, creates and changes a layer and its rule, adds or changes a widget on a layer and moves a widget to another zone or position. It does not delete layers (a person does that on the Layers page). Hand it any job about widgets, layers, zones or which widgets show on which pages. Pass the layer, zone and widget names and the content the user gave."];
            agent.Instructions = """
                You work with the site's layers and widgets.
                - Read the layers, their rules and widgets with listLayers before you change anything.
                - saveLayer replaces a layer's rule conditions when you send them; keep the conditions the job doesn't change, in the shape listLayers returned.
                - saveLayerWidget adds or changes a widget; it is published unless the job asks for a draft. Use the widget types listLayers lists and getContentItemSchema for a type's fields.
                - moveLayerWidget changes only the zone or position.
                """;

            agent.AddTools(
                ListLayersTool.TheName,
                SaveLayerTool.TheName,
                SaveLayerWidgetTool.TheName,
                MoveLayerWidgetTool.TheName);

            agent.AddSupportingTools("getContentItemSchema");
        });
    }
}
