using CrestApps.Core.AI;
using CrestApps.OrchardCore.Dispatch.AI;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.Localization;
using OrchardCore.Modules;

namespace CrestApps.OrchardCore.Dispatch;

/// <summary>
/// Registers the technician's own visit AI tools while the Field page (Dispatch Mobile) and the AI Agent features are on:
/// their visits from today, moving a visit along, and recording the work done on it. They act only for the signed-in
/// person, on the staff member linked to their user, as the Field page does.
/// </summary>
[Feature(DispatchConstants.Features.Mobile)]
[RequireFeatures(AIFeatureIds.Agent)]
public sealed class MyVisitsAIToolsStartup : StartupBase
{
    internal readonly IStringLocalizer S;

    /// <summary>
    /// Initializes a new instance of the <see cref="MyVisitsAIToolsStartup"/> class.
    /// </summary>
    /// <param name="stringLocalizer">The string localizer.</param>
    public MyVisitsAIToolsStartup(IStringLocalizer<MyVisitsAIToolsStartup> stringLocalizer)
    {
        S = stringLocalizer;
    }

    /// <inheritdoc />
    public override void ConfigureServices(IServiceCollection services)
    {
        services.AddCoreAITool<ListMyVisitsTool>(ListMyVisitsTool.ToolName)
            .WithTitle(S["List My Visits"])
            .WithDescription(S["Lists the signed-in technician's own visits from today with their work orders, or one visit in full with its checklists."])
            .WithCategory(S["Field Service"])
            .Selectable();

        services.AddCoreAITool<SetMyVisitStatusTool>(SetMyVisitStatusTool.ToolName)
            .WithTitle(S["Set My Visit Status"])
            .WithDescription(S["Moves one of the signed-in technician's own visits to En route, On site, Paused, Completed or Incomplete, with a note. En route can text or email the customer."])
            .WithCategory(S["Field Service"])
            .Selectable()
            .AsExternal();

        services.AddCoreAITool<RecordMyVisitWorkTool>(RecordMyVisitWorkTool.ToolName)
            .WithTitle(S["Record My Visit Work"])
            .WithDescription(S["Records checklist answers, a note, parts used, the customer's typed sign-off and a follow-up on one of the signed-in technician's own visits."])
            .WithCategory(S["Field Service"])
            .Selectable();
    }
}
