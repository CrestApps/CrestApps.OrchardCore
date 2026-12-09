using CrestApps.Core.AI;
using CrestApps.OrchardCore.Learning.AI.Tools;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.Localization;
using OrchardCore.Modules;

namespace CrestApps.OrchardCore.Learning.AI;

/// <summary>
/// Registers the authoring assistant AI tools when the Learning Authoring Assistant and the Orchard Core AI Agent
/// features are on: drafts of course outlines, quiz questions, rubrics and lesson translations, made as the Authoring
/// assistant page makes them. They need Use the learning authoring assistant and make only unpublished drafts.
/// </summary>
[Feature(LearningAIConstants.Features.Authoring)]
[RequireFeatures(AIFeatureIds.Agent)]
public sealed class AuthoringAIToolsStartup : StartupBase
{
    internal readonly IStringLocalizer S;

    /// <summary>
    /// Initializes a new instance of the <see cref="AuthoringAIToolsStartup"/> class.
    /// </summary>
    /// <param name="stringLocalizer">The string localizer.</param>
    public AuthoringAIToolsStartup(IStringLocalizer<AuthoringAIToolsStartup> stringLocalizer)
    {
        S = stringLocalizer;
    }

    /// <inheritdoc />
    public override void ConfigureServices(IServiceCollection services)
    {
        services.AddCoreAITool<DraftCourseOutlineTool>(DraftCourseOutlineTool.TheName)
            .WithTitle(S["Draft Course Outline"])
            .WithDescription(S["Drafts an unpublished course with sections and lessons from a topic, audience and lesson count, for an author to review."])
            .WithCategory(S["Learning"])
            .Selectable()
            .AsWrite();

        services.AddCoreAITool<DraftQuizQuestionsTool>(DraftQuizQuestionsTool.TheName)
            .WithTitle(S["Draft Quiz Questions"])
            .WithDescription(S["Drafts questions from a lesson into a question bank as retired drafts, never from answer keys."])
            .WithCategory(S["Learning"])
            .Selectable()
            .AsWrite();

        services.AddCoreAITool<DraftRubricTool>(DraftRubricTool.TheName)
            .WithTitle(S["Draft Rubric"])
            .WithDescription(S["Drafts an unpublished rubric (criteria and levels) for a task."])
            .WithCategory(S["Learning"])
            .Selectable()
            .AsWrite();

        services.AddCoreAITool<TranslateCourseItemTool>(TranslateCourseItemTool.TheName)
            .WithTitle(S["Translate Course Item"])
            .WithDescription(S["Drafts an unpublished translated copy of a lesson (title and body) into a language."])
            .WithCategory(S["Learning"])
            .Selectable()
            .AsWrite();
    }
}
