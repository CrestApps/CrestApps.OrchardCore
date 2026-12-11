using CrestApps.Core.AI;
using CrestApps.OrchardCore.Learning.AI.Tools;
using CrestApps.OrchardCore.Learning.Coursework;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.Localization;
using OrchardCore.Modules;

namespace CrestApps.OrchardCore.Learning.AI;

/// <summary>
/// Registers the score suggestion AI tool when the Learning Authoring Assistant (which brings scoring help), Learning
/// Coursework and the Orchard Core AI Agent feature are on.
/// </summary>
[Feature(LearningAIConstants.Features.Authoring)]
[RequireFeatures(AIFeatureIds.Agent, CourseworkConstants.Feature)]
public sealed class GradingAIToolsStartup : StartupBase
{
    internal readonly IStringLocalizer S;

    /// <summary>
    /// Initializes a new instance of the <see cref="GradingAIToolsStartup"/> class.
    /// </summary>
    /// <param name="stringLocalizer">The string localizer.</param>
    public GradingAIToolsStartup(IStringLocalizer<GradingAIToolsStartup> stringLocalizer)
    {
        S = stringLocalizer;
    }

    /// <inheritdoc />
    public override void ConfigureServices(IServiceCollection services)
    {
        services.AddCoreAITool<SuggestSubmissionScoreTool>(SuggestSubmissionScoreTool.TheName)
            .WithTitle(S["Suggest Submission Score"])
            .WithDescription(S["Suggests a score and feedback for a coursework submission for the grader to confirm, and records that AI helped."])
            .WithCategory(S["Learning"])
            .Selectable();
    }
}
