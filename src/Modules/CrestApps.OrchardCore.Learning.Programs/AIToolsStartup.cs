using CrestApps.Core.AI;
using CrestApps.OrchardCore.AI.Access;
using CrestApps.OrchardCore.AI.Calls;
using CrestApps.OrchardCore.AI.Records;
using CrestApps.OrchardCore.Learning.Programs.AI;
using CrestApps.OrchardCore.Learning.Programs.Core;
using CrestApps.OrchardCore.Learning.Programs.Models;
using CrestApps.OrchardCore.Staff.Core;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.Localization;
using OrchardCore.DisplayManagement.Handlers;
using OrchardCore.Modules;

namespace CrestApps.OrchardCore.Learning.Programs;

/// <summary>
/// Adds the required-training AI tools and record kind when the Orchard Core AI Agent feature is on: the rules, who each
/// covers, and previewing and running one.
/// </summary>
[Feature(ProgramsConstants.Features.RequiredLearning)]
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

        services.AddAIRecordKind<LearningRequirement>(LearningRequirementRecordKind.Name, kind => kind
            .WithTitle(S["Required learning rule"])
            .WithDescription(S["a rule that requires a course, a learning path, a certification path or a held certificate of a user audience or of named people, with a due date, reminders and escalation to the manager; TargetId takes the title or the id, UserNames takes user names separated by commas, and DueDate is yyyy-MM-dd with the due rule FixedDate. The site applies a new or changed rule that is enabled within the hour, and then about once a day: it enrolls the people it covers and tells them, so save one turned off when the user only wants to prepare it. Deleting a rule deletes its people's states and exemptions, and keeps the enrollments"])
            .WithPermission(LearningProgramsPermissions.ManageRequiredLearning)
            .FindUsing(LearningRequirementRecordKind.FindAsync)
            .ListUsing(LearningRequirementRecordKind.ListAsync)
            .NewUsing(LearningRequirementRecordKind.NewAsync)
            .ValidateUsing(LearningRequirementRecordKind.ValidateAsync)
            .SaveUsing(LearningRequirementRecordKind.SaveAsync)
            .DeleteUsing(LearningRequirementRecordKind.DeleteAsync)
            .WithProjection(LearningRequirementRecordKind.Project)
            .UseEditorReplay());
        services.AddDisplayDriver<LearningRequirement, LearningRequirementRecordDisplayDriver>();

        services.AddCoreAITool<ListRequiredLearningPeopleTool>(ListRequiredLearningPeopleTool.TheName)
            .WithTitle(S["List required learning people"])
            .WithDescription(S["Lists who required training covers, how far each person is, when it is due and why someone could not be enrolled."])
            .WithCategory(S["Learning"])
            .AsRead()
            .RequirePermission(LearningProgramsPermissions.ManageRequiredLearning)
            .Selectable();

        services.AddCoreAITool<PreviewRequiredLearningTool>(PreviewRequiredLearningTool.TheName)
            .WithTitle(S["Preview required learning"])
            .WithDescription(S["Shows who a required-training rule would enroll, tell and release if it ran now, without changing anything."])
            .WithCategory(S["Learning"])
            .AsRead()
            .RequirePermission(LearningProgramsPermissions.ManageRequiredLearning)
            .Selectable();

        services.AddCoreAITool<RunRequiredLearningTool>(RunRequiredLearningTool.TheName)
            .WithTitle(S["Run required learning"])
            .WithDescription(S["Applies a required-training rule now, after a preview: enrolls and tells the people it newly covers."])
            .WithCategory(S["Learning"])
            .AsExternal()
            .RequirePermission(LearningProgramsPermissions.ManageRequiredLearning)
            .Selectable();

        services.AddAIToolCallDescriber<RequiredLearningCallDescriber>(RunRequiredLearningTool.TheName);
    }
}
