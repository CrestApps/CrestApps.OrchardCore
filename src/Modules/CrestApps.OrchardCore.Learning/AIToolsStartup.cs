using CrestApps.Core.AI;
using CrestApps.OrchardCore.Learning.AITools;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.Localization;
using OrchardCore.Modules;

namespace CrestApps.OrchardCore.Learning;

/// <summary>
/// Registers the enrollment AI tools of the Learning feature when the Orchard Core AI Agent feature is on: find, read and
/// change enrollments as the Enrollments pages do, one person's learning record, and the overdue and expiring learners
/// within the caller's scope. Each tool checks the permission of the page it mirrors, on the enrollment where the page
/// does, so course staff work only on their own courses.
/// </summary>
[Feature(LearningConstants.Features.Learning)]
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
        services.AddCoreAITool<ListEnrollmentsTool>(ListEnrollmentsTool.TheName)
            .WithTitle(S["List Enrollments"])
            .WithDescription(S["Lists enrollments by course, person, status, number or needs review, within the user's scope (staff see their own courses)."])
            .WithCategory(S["Learning"])
            .Selectable();

        services.AddCoreAITool<GetEnrollmentTool>(GetEnrollmentTool.TheName)
            .WithTitle(S["Get Enrollment"])
            .WithDescription(S["Reads one enrollment: status, grants, dates, item-by-item progress, grade, review flag with its actions, and status history."])
            .WithCategory(S["Learning"])
            .Selectable();

        services.AddCoreAITool<EnrollLearnersTool>(EnrollLearnersTool.TheName)
            .WithTitle(S["Enroll Learners"])
            .WithDescription(S["Enrolls one or more people in a course, with an access end, a due date and optionally skipping the prerequisites."])
            .WithCategory(S["Learning"])
            .Selectable()
            .AsWrite()
            .RequireApproval();

        services.AddCoreAITool<ApproveEnrollmentTool>(ApproveEnrollmentTool.TheName)
            .WithTitle(S["Approve Enrollment"])
            .WithDescription(S["Approves a pending enrollment request."])
            .WithCategory(S["Learning"])
            .Selectable()
            .AsWrite()
            .RequireApproval();

        services.AddCoreAITool<RejectEnrollmentTool>(RejectEnrollmentTool.TheName)
            .WithTitle(S["Reject Enrollment"])
            .WithDescription(S["Declines a pending enrollment request, with a reason the learner is told."])
            .WithCategory(S["Learning"])
            .Selectable()
            .AsWrite()
            .RequireApproval();

        services.AddCoreAITool<SetEnrollmentStatusTool>(SetEnrollmentStatusTool.TheName)
            .WithTitle(S["Set Enrollment Status"])
            .WithDescription(S["Suspends, withdraws, reactivates or completes an enrollment, with a reason."])
            .WithCategory(S["Learning"])
            .Selectable()
            .AsWrite();

        services.AddCoreAITool<ExtendEnrollmentTool>(ExtendEnrollmentTool.TheName)
            .WithTitle(S["Extend Enrollment"])
            .WithDescription(S["Changes when an enrollment's access ends and its due date, with a reason."])
            .WithCategory(S["Learning"])
            .Selectable()
            .AsWrite();

        services.AddCoreAITool<ApproveCourseCompletionTool>(ApproveCourseCompletionTool.TheName)
            .WithTitle(S["Approve Course Completion"])
            .WithDescription(S["Gives the staff approval a course's completion criteria wait for."])
            .WithCategory(S["Learning"])
            .Selectable()
            .AsWrite();

        services.AddCoreAITool<ClearEnrollmentReviewTool>(ClearEnrollmentReviewTool.TheName)
            .WithTitle(S["Clear Enrollment Review"])
            .WithDescription(S["Clears the needs review flag of a completed enrollment whose result changed, with a note."])
            .WithCategory(S["Learning"])
            .Selectable()
            .AsWrite();

        services.AddCoreAITool<CompleteCourseItemForLearnerTool>(CompleteCourseItemForLearnerTool.TheName)
            .WithTitle(S["Complete Course Item for Learner"])
            .WithDescription(S["Marks one course item complete for a learner, with a reason (a staff override)."])
            .WithCategory(S["Learning"])
            .Selectable()
            .AsWrite();

        services.AddCoreAITool<GetLearnerRecordTool>(GetLearnerRecordTool.TheName)
            .WithTitle(S["Get Learner Record"])
            .WithDescription(S["Shows one person's learning: courses with status, progress, due dates and completions."])
            .WithCategory(S["Learning"])
            .Selectable();

        services.AddCoreAITool<ListOverdueLearnersTool>(ListOverdueLearnersTool.TheName)
            .WithTitle(S["Overdue Learners"])
            .WithDescription(S["Lists the learners whose course is overdue, within the user's scope."])
            .WithCategory(S["Learning"])
            .Selectable();

        services.AddCoreAITool<ListLearnersExpiringSoonTool>(ListLearnersExpiringSoonTool.TheName)
            .WithTitle(S["Learners Whose Access Ends Soon"])
            .WithDescription(S["Lists the learners whose access to a course ends soon, within the user's scope."])
            .WithCategory(S["Learning"])
            .Selectable();
    }
}

/// <summary>
/// Registers the cohort linking AI tool when Enrollment by Cohort and the Orchard Core AI Agent feature are on.
/// </summary>
[Feature(LearningConstants.Features.Cohorts)]
[RequireFeatures(AIFeatureIds.Agent)]
public sealed class CohortsAIToolsStartup : StartupBase
{
    internal readonly IStringLocalizer S;

    /// <summary>
    /// Initializes a new instance of the <see cref="CohortsAIToolsStartup"/> class.
    /// </summary>
    /// <param name="stringLocalizer">The string localizer.</param>
    public CohortsAIToolsStartup(IStringLocalizer<CohortsAIToolsStartup> stringLocalizer)
    {
        S = stringLocalizer;
    }

    /// <inheritdoc />
    public override void ConfigureServices(IServiceCollection services)
    {
        services.AddCoreAITool<SetLearningCohortsTool>(SetLearningCohortsTool.TheName)
            .WithTitle(S["Set Learning Cohorts"])
            .WithDescription(S["Links a course or learning path to cohorts, so their members are enrolled now and as they join."])
            .WithCategory(S["Learning"])
            .Selectable()
            .AsWrite()
            .RequireApproval();
    }
}

/// <summary>
/// Registers the learner's own AI tools of the learner pages when the Orchard Core AI Agent feature is on: the course
/// catalog (visitors too), the learner's transcript and marking an item done. They act only for the signed-in learner.
/// </summary>
[Feature(LearningConstants.Features.LearnerPages)]
[RequireFeatures(AIFeatureIds.Agent)]
public sealed class LearnerAIToolsStartup : StartupBase
{
    internal readonly IStringLocalizer S;

    /// <summary>
    /// Initializes a new instance of the <see cref="LearnerAIToolsStartup"/> class.
    /// </summary>
    /// <param name="stringLocalizer">The string localizer.</param>
    public LearnerAIToolsStartup(IStringLocalizer<LearnerAIToolsStartup> stringLocalizer)
    {
        S = stringLocalizer;
    }

    /// <inheritdoc />
    public override void ConfigureServices(IServiceCollection services)
    {
        services.AddCoreAITool<SearchCourseCatalogTool>(SearchCourseCatalogTool.TheName)
            .WithTitle(S["Search Course Catalog"])
            .WithDescription(S["Searches the course catalog by text or category, with a link to each course and whether the person can enroll. Works for visitors too."])
            .WithCategory(S["Learning"])
            .Selectable();

        services.AddCoreAITool<GetMyTranscriptTool>(GetMyTranscriptTool.TheName)
            .WithTitle(S["My Transcript"])
            .WithDescription(S["Lists the signed-in learner's completed courses with completion dates, grades and certificate links."])
            .WithCategory(S["Learning"])
            .Selectable();

        services.AddCoreAITool<MarkMyCourseItemDoneTool>(MarkMyCourseItemDoneTool.TheName)
            .WithTitle(S["Mark My Course Item Done"])
            .WithDescription(S["Marks an item of the signed-in learner's own course done, when the item is completed by marking it done."])
            .WithCategory(S["Learning"])
            .Selectable()
            .AsWrite();
    }
}

/// <summary>
/// Registers the learner's self-enrollment AI tool when Self Enrollment and the Orchard Core AI Agent feature are on.
/// </summary>
[Feature(LearningConstants.Features.SelfEnrollment)]
[RequireFeatures(AIFeatureIds.Agent)]
public sealed class SelfEnrollmentAIToolsStartup : StartupBase
{
    internal readonly IStringLocalizer S;

    /// <summary>
    /// Initializes a new instance of the <see cref="SelfEnrollmentAIToolsStartup"/> class.
    /// </summary>
    /// <param name="stringLocalizer">The string localizer.</param>
    public SelfEnrollmentAIToolsStartup(IStringLocalizer<SelfEnrollmentAIToolsStartup> stringLocalizer)
    {
        S = stringLocalizer;
    }

    /// <inheritdoc />
    public override void ConfigureServices(IServiceCollection services)
    {
        services.AddCoreAITool<EnrollMeInCourseTool>(EnrollMeInCourseTool.TheName)
            .WithTitle(S["Enroll Me in Course"])
            .WithDescription(S["Enrolls the signed-in learner in a course that takes self-enrollment, at once or as a request waiting for approval. Never takes an enrollment key."])
            .WithCategory(S["Learning"])
            .Selectable()
            .AsWrite();
    }
}
