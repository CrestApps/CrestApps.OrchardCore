using CrestApps.Core.AI;
using CrestApps.OrchardCore.AI.Access;
using CrestApps.OrchardCore.Learning.Programs.AI;
using CrestApps.OrchardCore.Learning.Programs.Core;
using CrestApps.OrchardCore.Learning.Programs.Models;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.Localization;
using OrchardCore.Modules;

namespace CrestApps.OrchardCore.Learning.Programs;

/// <summary>
/// Adds the AI tool that shows managers the required training of their own reports, when the Orchard Core AI Agent
/// feature is on.
/// </summary>
[Feature(ProgramsConstants.Features.TeamLearning)]
[RequireFeatures(AIFeatureIds.Agent)]
public sealed class TeamLearningAIToolsStartup : StartupBase
{
    internal readonly IStringLocalizer S;

    /// <summary>
    /// Initializes a new instance of the <see cref="TeamLearningAIToolsStartup"/> class.
    /// </summary>
    /// <param name="stringLocalizer">The string localizer.</param>
    public TeamLearningAIToolsStartup(IStringLocalizer<TeamLearningAIToolsStartup> stringLocalizer)
    {
        S = stringLocalizer;
    }

    /// <inheritdoc/>
    public override void ConfigureServices(IServiceCollection services)
        => services.AddCoreAITool<GetTeamRequiredLearningTool>(GetTeamRequiredLearningTool.TheName)
            .WithTitle(S["Get team required learning"])
            .WithDescription(S["Shows a manager the required training of the people who report to them, with states and due dates."])
            .WithCategory(S["Learning"])
            .AsRead()
            .RequirePermission(LearningProgramsPermissions.ViewTeamLearning)
            .Selectable();
}
