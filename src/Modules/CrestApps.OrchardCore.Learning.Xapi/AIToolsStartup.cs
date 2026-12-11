using CrestApps.Core.AI;
using CrestApps.OrchardCore.Learning.Xapi.AITools;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.Localization;
using OrchardCore.Modules;

namespace CrestApps.OrchardCore.Learning.Xapi;

/// <summary>
/// Registers the learning statement AI tools when the Learning Record Store and the Orchard Core AI Agent feature are on:
/// list and read the stored xAPI statements, as the Learning statements page does, with Read all learning statements.
/// </summary>
[Feature(XapiConstants.Features.LearningRecordStore)]
[RequireFeatures(AIFeatureIds.Agent)]
public sealed class AIToolsStartup : StartupBase
{
    internal readonly IStringLocalizer S;

    /// <summary>
    /// Initializes a new instance of the <see cref="AIToolsStartup"/> class.
    /// </summary>
    /// <param name="stringLocalizer">The string localizer.</param>
    public AIToolsStartup(IStringLocalizer<AIToolsStartup> stringLocalizer)
    {
        S = stringLocalizer;
    }

    /// <inheritdoc />
    public override void ConfigureServices(IServiceCollection services)
    {
        services.AddCoreAITool<ListLearningStatementsTool>(ListLearningStatementsTool.TheName)
            .WithTitle(S["List Learning Statements"])
            .WithDescription(S["Lists xAPI statements filtered by actor, verb, activity, registration and dates."])
            .WithCategory(S["Learning"])
            .Selectable();

        services.AddCoreAITool<GetLearningStatementTool>(GetLearningStatementTool.TheName)
            .WithTitle(S["Get Learning Statement"])
            .WithDescription(S["Reads one xAPI statement with its summary and JSON."])
            .WithCategory(S["Learning"])
            .Selectable();
    }
}
