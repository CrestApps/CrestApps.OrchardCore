using CrestApps.Core.AI;
using CrestApps.OrchardCore.Learning.Coursework.AITools;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.Localization;
using OrchardCore.Modules;

namespace CrestApps.OrchardCore.Learning.Coursework;

/// <summary>
/// Registers the coursework AI tools when Learning Coursework and the Orchard Core AI Agent feature are on: for graders,
/// listing, reading, grading, returning and signing off work as the coursework grading pages do; for the signed-in
/// learner, their own feedback and handing in typed work; and the coursework item's settings, as its editor card does.
/// </summary>
[Feature(CourseworkConstants.Feature)]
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
        services.AddCoreAITool<ListCourseworkSubmissionsTool>(ListCourseworkSubmissionsTool.TheName)
            .WithTitle(S["List Coursework Submissions"])
            .WithDescription(S["Lists the submissions of a coursework item with the learner, status (submitted, graded, returned), whether it was late, and the grade."])
            .WithCategory(S["Learning"])
            .Selectable();

        services.AddCoreAITool<GetCourseworkSubmissionTool>(GetCourseworkSubmissionTool.TheName)
            .WithTitle(S["Get Coursework Submission"])
            .WithDescription(S["Reads one coursework submission: text, file names, rubric, earlier grades and feedback (never file contents)."])
            .WithCategory(S["Learning"])
            .Selectable();

        services.AddCoreAITool<GradeCourseworkSubmissionTool>(GradeCourseworkSubmissionTool.TheName)
            .WithTitle(S["Grade Coursework Submission"])
            .WithDescription(S["Grades a coursework submission by rubric levels or points, with feedback; a regrade needs a reason and Override grades."])
            .WithCategory(S["Learning"])
            .Selectable()
            .AsWrite()
            .RequireApproval();

        services.AddCoreAITool<ReturnCourseworkSubmissionTool>(ReturnCourseworkSubmissionTool.TheName)
            .WithTitle(S["Return Coursework Submission"])
            .WithDescription(S["Returns a coursework submission to the learner for resubmission, with feedback."])
            .WithCategory(S["Learning"])
            .Selectable()
            .AsWrite()
            .RequireApproval();

        services.AddCoreAITool<StartCourseworkSignOffTool>(StartCourseworkSignOffTool.TheName)
            .WithTitle(S["Start Coursework Sign-Off"])
            .WithDescription(S["Opens a sign-off for a learner on coursework that takes no hand-in (a practical check), ready to grade."])
            .WithCategory(S["Learning"])
            .Selectable()
            .AsWrite();

        services.AddCoreAITool<GetMyCourseworkFeedbackTool>(GetMyCourseworkFeedbackTool.TheName)
            .WithTitle(S["My Coursework Feedback"])
            .WithDescription(S["For the signed-in learner: their submissions for a coursework item with status, grade and feedback."])
            .WithCategory(S["Learning"])
            .Selectable();

        services.AddCoreAITool<SubmitMyCourseworkTool>(SubmitMyCourseworkTool.TheName)
            .WithTitle(S["Submit My Coursework"])
            .WithDescription(S["For the signed-in learner: hands in a typed answer for coursework that takes text."])
            .WithCategory(S["Learning"])
            .Selectable()
            .AsWrite();

        services.AddCoreAITool<SaveCourseworkSettingsTool>(SaveCourseworkSettingsTool.TheName)
            .WithTitle(S["Save Coursework Settings"])
            .WithDescription(S["Changes a coursework item's settings: due date, late penalty and closing, what it takes, file rules, resubmission, and the rubric or points."])
            .WithCategory(S["Learning"])
            .Selectable()
            .AsWrite();
    }
}
