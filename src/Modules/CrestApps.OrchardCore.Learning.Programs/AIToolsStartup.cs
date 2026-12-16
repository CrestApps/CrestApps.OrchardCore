using CrestApps.Core.AI;
using CrestApps.Core.AI.Agents;
using CrestApps.OrchardCore.AI.Records;
using CrestApps.OrchardCore.Learning.Programs.AITools;
using CrestApps.OrchardCore.Learning.Programs.Core;
using CrestApps.OrchardCore.Learning.Programs.Models;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.Localization;
using OrchardCore.DisplayManagement.Handlers;
using OrchardCore.Modules;

namespace CrestApps.OrchardCore.Learning.Programs;

/// <summary>
/// Registers the learning path AI tools when Learning Paths and the Orchard Core AI Agent feature are on: the people on a
/// path, its stages, starting a person, and the learner's own required learning and paths.
/// </summary>
[Feature(ProgramsConstants.Features.Paths)]
[RequireFeatures(AIFeatureIds.Agent)]
public sealed class PathsAIToolsStartup : StartupBase
{
    internal readonly IStringLocalizer S;

    /// <summary>
    /// Initializes a new instance of the <see cref="PathsAIToolsStartup"/> class.
    /// </summary>
    /// <param name="stringLocalizer">The string localizer.</param>
    public PathsAIToolsStartup(IStringLocalizer<PathsAIToolsStartup> stringLocalizer)
    {
        S = stringLocalizer;
    }

    /// <inheritdoc />
    public override void ConfigureServices(IServiceCollection services)
    {
        services.AddCoreAITool<ListLearningPathPeopleTool>(ListLearningPathPeopleTool.TheName)
            .WithTitle(S["List Learning Path People"])
            .WithDescription(S["Lists the people on a learning path by state, with the stage each is on."])
            .WithCategory(S["Learning"])
            .Selectable();

        services.AddCoreAITool<SaveLearningPathTool>(SaveLearningPathTool.TheName)
            .WithTitle(S["Save Learning Path"])
            .WithDescription(S["Creates a learning path or changes one, and sets its stages (course sets joined by then, and or or, each completed by all, any one or a number of courses) and whether people may start it themselves."])
            .WithCategory(S["Learning"])
            .Selectable()
            .AsWrite();

        services.AddCoreAITool<StartLearningPathForUserTool>(StartLearningPathForUserTool.TheName)
            .WithTitle(S["Start Learning Path for User"])
            .WithDescription(S["Starts a person on a learning path, enrolling them in its first stage."])
            .WithCategory(S["Learning"])
            .Selectable()
            .AsWrite()
            .RequireApproval();

        services.AddCoreAITool<GetMyRequiredLearningTool>(GetMyRequiredLearningTool.TheName)
            .WithTitle(S["My Required Learning"])
            .WithDescription(S["For the signed-in learner: what is required of them, with due dates and states, and their learning paths with progress."])
            .WithCategory(S["Learning"])
            .Selectable();

        services.AddCoreAITool<StartMyLearningPathTool>(StartMyLearningPathTool.TheName)
            .WithTitle(S["Start My Learning Path"])
            .WithDescription(S["For the signed-in learner: starts a learning path that allows self-start."])
            .WithCategory(S["Learning"])
            .Selectable()
            .AsWrite();
    }
}

/// <summary>
/// Registers the required learning AI tools and the <c>learningRequirement</c> record kind when Required Learning and the
/// Orchard Core AI Agent feature are on: who a rule covers, previewing and running it, exemptions, and the rules
/// themselves through the generic record tools.
/// </summary>
[Feature(ProgramsConstants.Features.RequiredLearning)]
[RequireFeatures(AIFeatureIds.Agent)]
public sealed class RequiredLearningAIToolsStartup : StartupBase
{
    internal readonly IStringLocalizer S;

    /// <summary>
    /// Initializes a new instance of the <see cref="RequiredLearningAIToolsStartup"/> class.
    /// </summary>
    /// <param name="stringLocalizer">The string localizer.</param>
    public RequiredLearningAIToolsStartup(IStringLocalizer<RequiredLearningAIToolsStartup> stringLocalizer)
    {
        S = stringLocalizer;
    }

    /// <inheritdoc />
    public override void ConfigureServices(IServiceCollection services)
    {
        services.AddCoreAITool<ListRequiredLearningPeopleTool>(ListRequiredLearningPeopleTool.TheName)
            .WithTitle(S["List Required Learning People"])
            .WithDescription(S["Lists the people a required-learning rule covers by state, with due dates."])
            .WithCategory(S["Learning"])
            .Selectable();

        services.AddCoreAITool<PreviewRequiredLearningTool>(PreviewRequiredLearningTool.TheName)
            .WithTitle(S["Preview Required Learning"])
            .WithDescription(S["Shows who a required-learning rule would cover and who already has it, before running it."])
            .WithCategory(S["Learning"])
            .Selectable();

        services.AddCoreAITool<RunRequiredLearningTool>(RunRequiredLearningTool.TheName)
            .WithTitle(S["Run Required Learning"])
            .WithDescription(S["Runs a required-learning rule now: enrolls the newly required, drops the no-longer-required, and notifies them."])
            .WithCategory(S["Learning"])
            .Selectable()
            .AsWrite()
            .RequireApproval();

        services.AddCoreAITool<ExemptFromRequiredLearningTool>(ExemptFromRequiredLearningTool.TheName)
            .WithTitle(S["Exempt From Required Learning"])
            .WithDescription(S["Exempts a person from a required-learning rule with a reason (no evidence file)."])
            .WithCategory(S["Learning"])
            .Selectable()
            .AsWrite();

        services.AddCoreAITool<RemoveRequiredLearningExemptionTool>(RemoveRequiredLearningExemptionTool.TheName)
            .WithTitle(S["Remove Required Learning Exemption"])
            .WithDescription(S["Takes an exemption back, so the person is required again; the exemption's evidence file is deleted."])
            .WithCategory(S["Learning"])
            .Selectable()
            .AsDestructive();

        services.AddAIRecordKind<LearningRequirement>(LearningRequirementRecordKind.Name, kind => kind
            .WithTitle(S["Learning requirement"])
            .WithDescription(S["a required-learning rule: what is required (TargetKind Course, LearningPath or CertificationPath, and the TargetId of that course or path), of whom (AudienceName, the name of a user audience, and UserNames, user names separated by commas; at least one), when it is due (DueRule None, FixedDate with DueDate as yyyy-MM-dd, DaysAfterRequired or DaysAfterHire with DueDays), ReminderDays (days before the due date, such as \"7, 1\"), EscalateAfterDays (days after the due date the manager is told) and Enabled. Saving does not run the rule: it runs within the hour, or with runRequiredLearning. Deleting keeps the enrollments it made and deletes the evidence files of its exemptions"])
            .WithPermission(LearningProgramsPermissions.ManageRequiredLearning)
            .FindUsing(LearningRequirementRecordKind.FindAsync)
            .NewUsing(LearningRequirementRecordKind.NewAsync)
            .ListUsing(LearningRequirementRecordKind.ListAsync)
            .ValidateUsing(LearningRequirementRecordKind.ValidateAsync)
            .SaveUsing(LearningRequirementRecordKind.SaveAsync)
            .DeleteUsing(LearningRequirementRecordKind.DeleteAsync)
            .WithProjection(LearningRequirementRecordKind.Project)
            .UseEditorReplay());

        services.AddScoped<IDisplayDriver<LearningRequirement>, LearningRequirementRecordDisplayDriver>();
    }
}

/// <summary>
/// Registers the team required learning AI tool when Team Learning and the Orchard Core AI Agent feature are on.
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

    /// <inheritdoc />
    public override void ConfigureServices(IServiceCollection services)
    {
        services.AddCoreAITool<GetTeamRequiredLearningTool>(GetTeamRequiredLearningTool.TheName)
            .WithTitle(S["Team Required Learning"])
            .WithDescription(S["For a manager: the required learning of everyone reporting to them, directly or not, with state and due date, overdue first."])
            .WithCategory(S["Learning"])
            .Selectable();
    }
}

/// <summary>
/// Adds the Learning Programs Agent while Required Learning and the AI Agent feature are on: required-learning rules (the
/// <c>learningRequirement</c> record kind), who they cover, previews, runs and exemptions, a manager's view of the team,
/// and learning paths with their people.
/// </summary>
[Feature(ProgramsConstants.Features.RequiredLearning)]
[RequireFeatures(AIFeatureIds.Agent)]
public sealed class ProgramsAIAgentStartup : StartupBase
{
    /// <summary>
    /// The name of the agent.
    /// </summary>
    public const string AgentName = "learning-programs-agent";

    internal readonly IStringLocalizer S;

    /// <summary>
    /// Initializes a new instance of the <see cref="ProgramsAIAgentStartup"/> class.
    /// </summary>
    /// <param name="stringLocalizer">The string localizer.</param>
    public ProgramsAIAgentStartup(IStringLocalizer<ProgramsAIAgentStartup> stringLocalizer)
    {
        S = stringLocalizer;
    }

    /// <inheritdoc/>
    public override void ConfigureServices(IServiceCollection services)
    {
        services.AddAIAgent(AgentName, agent =>
        {
            agent.DisplayText = S["Learning Programs Agent"];
            agent.Description = S["Works with required learning and learning paths: lists, adds, changes and deletes required-learning rules (what is required of which audience or people, the due date, reminders and escalation), previews and runs them, lists who a rule covers by state, exempts people or takes an exemption back, shows a manager the required learning of everyone reporting to them, creates a learning path or sets an existing one's stages, lists the people on a path and starts a person on one. Hand it any job about required or mandatory training, compliance due dates, exemptions, a team's required learning, or learning paths. Pass the rule, path or person by name when known."];
            agent.Instructions = """
                You manage required learning and learning paths.
                - Required-learning rules are the learningRequirement record kind: list them with listRecords, read one with getRecord, add or change one with saveRecord, and delete one with deleteRecord (its enrollments stay; the evidence files of its exemptions are deleted). Call getRecord or saveRecord with dryRun first when unsure of the fields.
                - A rule requires a course, a learning path or a certification path (TargetKind and TargetId) of a user audience (AudienceName) and/or named people (UserNames). Saving does not run it: it runs within the hour, or use runRequiredLearning, which enrolls the newly required and tells them.
                - previewRequiredLearning shows who a rule would cover before running it. listRequiredLearningPeople lists who it covers by state (Required, InProgress, Overdue, Completed, Exempt, NotRequired) with due dates.
                - exemptFromRequiredLearning exempts a person with a reason; an evidence file is added on the page, never here. removeRequiredLearningExemption takes the exemption back and deletes its evidence file.
                - getTeamRequiredLearning shows the signed-in manager the required learning of everyone reporting to them, overdue first.
                - Find the courses of a path or a rule by title or code with findCourses.
                - To find a learning path by its title, use listContentItems with the content type LearningPath and the title as text; it gives the content item id that saveLearningPath, listLearningPathPeople and startLearningPathForUser take as pathId.
                - The course sets you give saveLearningPath replace all of the path's sets, so read the current ones first with getContentItemById and send them along with the change. It reads the published version: when the path has unpublished changes, say so and ask before you replace its sets.
                - saveLearningPath creates a path when given a title and no pathId (it returns the new pathId), or changes the path with that pathId; it sets the path's course sets (Then starts a new stage; And/Or join sets within a stage; All, Any or AtLeast a number of courses complete a set) and whether people may start it themselves; it publishes unless publish is false or the user may not publish, when it saves a draft (say which). listLearningPathPeople lists who is on a path; startLearningPathForUser starts a person on it, enrolling them in its first courses.
                - Times come back in the user's time zone; give them as they are. When a tool refuses, say why in plain words; never claim a change a tool did not make.
                """;

            agent.AddTools(
                "getTeamRequiredLearning",
                "listRequiredLearningPeople",
                "runRequiredLearning",
                "exemptFromRequiredLearning",
                "removeRequiredLearningExemption",
                "listLearningPathPeople",
                "previewRequiredLearning",
                "saveLearningPath",
                "startLearningPathForUser",
                "listRecords",
                "getRecord",
                "saveRecord",
                "deleteRecord");

            agent.AddSupportingTools("findCourses", "listContentItems", "getContentItemById");
        });
    }
}
