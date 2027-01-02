using CrestApps.Core.AI;
using CrestApps.OrchardCore.AI.Access;
using CrestApps.OrchardCore.AI.Calls;
using CrestApps.OrchardCore.Learning.AI.Access;
using CrestApps.OrchardCore.Learning.AI;
using CrestApps.OrchardCore.Staff.Core;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.Localization;
using OrchardCore.Modules;

namespace CrestApps.OrchardCore.Learning;

/// <summary>
/// Adds the enrollment AI tools when the Orchard Core AI Agent feature is on: who is enrolled in what, what a person
/// learned, and enrolling people and changing their enrollments.
/// </summary>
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

    /// <inheritdoc/>
    public override void ConfigureServices(IServiceCollection services)
    {
        services.AddPersonLookup();
        services.AddScoped<LearningAIRecords>();

        services.AddCoreAITool<ListEnrollmentsTool>(ListEnrollmentsTool.TheName)
            .WithTitle(S["List enrollments"])
            .WithDescription(S["Lists course enrollments with their status, progress and due date, for the courses the user may see."])
            .WithCategory(S["Learning"])
            .AsRead()
            .RequirePolicy<ListEnrollmentsPolicy>()
            .Selectable();

        services.AddCoreAITool<GetLearnerRecordTool>(GetLearnerRecordTool.TheName)
            .WithTitle(S["Get learner record"])
            .WithDescription(S["Shows every course a person took or is taking. Someone without the permission to view learner records sees only their own."])
            .WithCategory(S["Learning"])
            .AsRead()
            .RequirePolicy<LearnerRecordPolicy>()
            .Selectable();

        services.AddCoreAITool<EnrollLearnersTool>(EnrollLearnersTool.TheName)
            .WithTitle(S["Enroll learners"])
            .WithDescription(S["Enrolls people or a whole team in a course and tells them. Who is enrolled already is left as they are and named."])
            .WithCategory(S["Learning"])
            .AsExternal()
            .RequirePolicy<EnrollLearnersPolicy>()
            .Selectable();

        services.AddCoreAITool<SetEnrollmentStatusTool>(SetEnrollmentStatusTool.TheName)
            .WithTitle(S["Set enrollment status"])
            .WithDescription(S["Approves, declines, suspends, resumes, withdraws or completes an enrollment. Withdrawing and completing can't be undone."])
            .WithCategory(S["Learning"])
            .AsDestructive()
            .RequirePolicy<ManageEnrollmentPolicy>()
            .Selectable();

        services.AddAIToolCallDescriber<EnrollmentCallDescriber>(EnrollLearnersTool.TheName, SetEnrollmentStatusTool.TheName);

        services.AddCoreAITool<ExtendEnrollmentTool>(ExtendEnrollmentTool.TheName)
            .WithTitle(S["Extend enrollment"])
            .WithDescription(S["Gives a learner more time: a new due date, a later end of the access, or both."])
            .WithCategory(S["Learning"])
            .AsWrite()
            .RequirePolicy<ManageEnrollmentPolicy>()
            .Selectable();
    }
}
