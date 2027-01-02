using CrestApps.Core.AI;
using CrestApps.OrchardCore.AI.Core;
using CrestApps.OrchardCore.Tickets.AI;
using CrestApps.OrchardCore.Tickets.AI.Access;
using CrestApps.OrchardCore.TimeTracker;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.Localization;
using OrchardCore.Modules;

namespace CrestApps.OrchardCore.Tickets;

/// <summary>
/// The AI tool that logs time on a ticket, while Time Tracker keeps it.
/// </summary>
[RequireFeatures(AIFeatureIds.Agent, TimeTrackerConstants.Features.TimeTracker)]
public sealed class AITimeToolsStartup : StartupBase
{
    internal readonly IStringLocalizer S;

    /// <summary>
    /// Initializes a new instance of the <see cref="AITimeToolsStartup"/> class.
    /// </summary>
    /// <param name="stringLocalizer">The string localizer.</param>
    public AITimeToolsStartup(IStringLocalizer<AITimeToolsStartup> stringLocalizer)
    {
        S = stringLocalizer;
    }

    /// <inheritdoc/>
    public override void ConfigureServices(IServiceCollection services)
        => services.AddCoreAITool<LogTicketTimeTool>(LogTicketTimeTool.TheName)
            .WithTitle(S["Log ticket time"])
            .WithDescription(S["Logs time the user spent on a ticket they may reply to."])
            .WithCategory(S["Tickets"])
            .AsWrite()
            .RequirePolicy<TicketPolicy>()
            .Selectable();
}
