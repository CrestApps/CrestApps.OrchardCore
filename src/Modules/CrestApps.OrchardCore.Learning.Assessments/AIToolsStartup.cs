using CrestApps.Core.AI;
using CrestApps.OrchardCore.AI.Records;
using CrestApps.OrchardCore.Learning.Assessments.AITools;
using CrestApps.OrchardCore.Learning.Assessments.Models;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.Localization;
using OrchardCore.Modules;

namespace CrestApps.OrchardCore.Learning.Assessments;

/// <summary>
/// Registers the grading queue AI tool of Learning Assessments when the Orchard Core AI Agent feature is on: the work
/// waiting to be graded in the courses the caller grades, as the Grading page lists it.
/// </summary>
[Feature(AssessmentsConstants.Features.Assessments)]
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
        services.AddCoreAITool<ListGradingQueueTool>(ListGradingQueueTool.TheName)
            .WithTitle(S["List Grading Queue"])
            .WithDescription(S["Lists the work waiting to be graded across the user's courses (quiz attempts with open answers, coursework submissions), oldest first, with the link to grade each."])
            .WithCategory(S["Learning"])
            .Selectable();
    }
}

/// <summary>
/// Registers the gradebook AI tool and the <c>gradeScale</c> record kind of the Learning Gradebook feature when the
/// Orchard Core AI Agent feature is on. Grade scales are written through their editor with the Grade scales page's rules
/// and need Manage grade scales.
/// </summary>
[Feature(AssessmentsConstants.Features.Gradebook)]
[RequireFeatures(AIFeatureIds.Agent)]
public sealed class GradebookAIToolsStartup : StartupBase
{
    internal readonly IStringLocalizer S;

    /// <summary>
    /// Initializes a new instance of the <see cref="GradebookAIToolsStartup"/> class.
    /// </summary>
    /// <param name="stringLocalizer">The string localizer.</param>
    public GradebookAIToolsStartup(IStringLocalizer<GradebookAIToolsStartup> stringLocalizer)
    {
        S = stringLocalizer;
    }

    /// <inheritdoc />
    public override void ConfigureServices(IServiceCollection services)
    {
        services.AddCoreAITool<GetCourseGradebookTool>(GetCourseGradebookTool.TheName)
            .WithTitle(S["Get Course Gradebook"])
            .WithDescription(S["Shows a course's gradebook: every learner, every graded item, the category breakdown and the course grade on a grade scale (up to 500 learners)."])
            .WithCategory(S["Learning"])
            .Selectable();

        services.AddAIRecordKind<GradeScale>(GradeScaleRecordKind.Name, kind => kind
            .WithTitle(S["Grade scale"])
            .WithDescription(S["a grade scale the gradebook shows course grades on: its name and its bands, each a lowest percentage, a label (such as A or Pass) and whether it passes. The bands must go down to 0% and start at different percentages; the name must be unique"])
            .WithPermission(AssessmentPermissions.ManageGradeScales)
            .WithProjection(GradeScaleRecordKind.Project)
            .FindUsing(GradeScaleRecordKind.FindAsync)
            .NewUsing(GradeScaleRecordKind.NewAsync)
            .ListUsing(GradeScaleRecordKind.ListAsync)
            .ValidateUsing(GradeScaleRecordKind.ValidateAsync)
            .SaveUsing(GradeScaleRecordKind.SaveAsync)
            .DeleteUsing(GradeScaleRecordKind.DeleteAsync)
            .UseEditorReplay());
    }
}
