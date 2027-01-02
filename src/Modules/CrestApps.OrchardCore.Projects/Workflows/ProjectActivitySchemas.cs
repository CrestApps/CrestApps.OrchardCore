using CrestApps.OrchardCore.Recipes.Core.Schemas.Workflows;
using Json.Schema;

namespace CrestApps.OrchardCore.Projects.Workflows;

/// <summary>
/// Describes a Projects event, which has no settings, to CrestApps Recipes.
/// </summary>
internal abstract class ProjectsEventSchema : WorkflowActivitySchemaDefinitionBase
{
    protected override string Category => "Projects";

    protected override IEnumerable<string> Outcomes => ["Done"];

    protected override IEnumerable<(string Name, JsonSchemaBuilder Schema)> GetPropertyDefinitions(WorkflowActivitySchemaContext context)
        => [];
}

/// <summary>
/// Describes a Projects task to CrestApps Recipes.
/// </summary>
internal abstract class ProjectsTaskSchema : WorkflowActivitySchemaDefinitionBase
{
    protected override string Category => "Projects";

    protected override IEnumerable<string> Outcomes => ["Done", "Refused", "NotFound"];

    protected static JsonSchemaBuilder Text(string description)
        => WorkflowActivitySchemaBuilders.String(description + " A plain string that supports Liquid.");
}

internal sealed class ProjectCreatedEventSchema : ProjectsEventSchema
{
    public override string Name => nameof(ProjectCreatedEvent);

    protected override string DisplayText => "Project Created";

    protected override string Description => "Starts when a project is created. Input: ProjectId, Number, Name, AccountId, ManagerUserId and Status.";
}

internal sealed class ProjectUpdatedEventSchema : ProjectsEventSchema
{
    public override string Name => nameof(ProjectUpdatedEvent);

    protected override string DisplayText => "Project Updated";

    protected override string Description => "Starts when a project is saved. Input: ProjectId, Number, Name, AccountId, ManagerUserId and Status.";
}

internal sealed class ProjectDeletedEventSchema : ProjectsEventSchema
{
    public override string Name => nameof(ProjectDeletedEvent);

    protected override string DisplayText => "Project Deleted";

    protected override string Description => "Starts when a project is deleted. Input: ProjectId, Number, Name, AccountId, ManagerUserId and Status.";
}

internal sealed class ProjectStatusChangedEventSchema : ProjectsEventSchema
{
    public override string Name => nameof(ProjectStatusChangedEvent);

    protected override string DisplayText => "Project Status Changed";

    protected override string Description => "Starts when a project's status changes. Input: ProjectId, Number, Name, Status and PreviousStatus.";
}

internal sealed class ProjectClosedEventSchema : ProjectsEventSchema
{
    public override string Name => nameof(ProjectClosedEvent);

    protected override string DisplayText => "Project Closed";

    protected override string Description => "Starts when a project is closed. Input: ProjectId, Number, Name and CloseOverrideReason.";
}

internal sealed class ProjectTaskCreatedEventSchema : ProjectsEventSchema
{
    public override string Name => nameof(ProjectTaskCreatedEvent);

    protected override string DisplayText => "Project Task Created";

    protected override string Description => "Starts when a task is added to a project. Input: ProjectId, TaskId, Number, Title, Status, AssigneeUserId and IsMilestone.";
}

internal sealed class ProjectTaskUpdatedEventSchema : ProjectsEventSchema
{
    public override string Name => nameof(ProjectTaskUpdatedEvent);

    protected override string DisplayText => "Project Task Updated";

    protected override string Description => "Starts when a project task is saved. Input: ProjectId, TaskId, Number, Title, Status, AssigneeUserId and IsMilestone.";
}

internal sealed class ProjectTaskDeletedEventSchema : ProjectsEventSchema
{
    public override string Name => nameof(ProjectTaskDeletedEvent);

    protected override string DisplayText => "Project Task Deleted";

    protected override string Description => "Starts when a project task is deleted. Input: ProjectId, TaskId, Number, Title, Status, AssigneeUserId and IsMilestone.";
}

internal sealed class ProjectTaskStatusChangedEventSchema : ProjectsEventSchema
{
    public override string Name => nameof(ProjectTaskStatusChangedEvent);

    protected override string DisplayText => "Project Task Status Changed";

    protected override string Description => "Starts when a project task's status changes. Input: ProjectId, TaskId, Number, Title, Status and PreviousStatus.";
}

internal sealed class ProjectTaskRescheduledEventSchema : ProjectsEventSchema
{
    public override string Name => nameof(ProjectTaskRescheduledEvent);

    protected override string DisplayText => "Project Task Rescheduled";

    protected override string Description => "Starts when a recalculation moves a task's dates. Input: ProjectId, TaskId, Number, Title, StartUtc, FinishUtc and Critical.";
}

internal sealed class MilestoneAchievedEventSchema : ProjectsEventSchema
{
    public override string Name => nameof(MilestoneAchievedEvent);

    protected override string DisplayText => "Milestone Achieved";

    protected override string Description => "Starts once when a milestone is achieved. Input: ProjectId, TaskId, Number, Title, AchievedUtc and BillingTrigger.";
}

internal sealed class ProjectTypeChangedEventSchema : ProjectsEventSchema
{
    public override string Name => nameof(ProjectTypeChangedEvent);

    protected override string DisplayText => "Project Type Changed";

    protected override string Description => "Starts when a project type is added, changed or removed. Input: ProjectTypeId, Name, Active and Change (Created, Updated or Deleted).";
}

internal sealed class ChangeProjectStatusTaskSchema : ProjectsTaskSchema
{
    public override string Name => nameof(ChangeProjectStatusTask);

    protected override string DisplayText => "Change Project Status";

    protected override string Description => "Moves a project to a status its life cycle allows; closing is refused while something keeps the project from closing.";

    protected override IEnumerable<(string Name, JsonSchemaBuilder Schema)> GetPropertyDefinitions(WorkflowActivitySchemaContext context)
    {
        yield return ("Project", Text("The project, by id or number."));
        yield return ("Status", Text("Planning, Active, OnHold, Completed, Closed or Cancelled."));
    }
}

internal sealed class RecalculateProjectScheduleTaskSchema : ProjectsTaskSchema
{
    public override string Name => nameof(RecalculateProjectScheduleTask);

    protected override string DisplayText => "Recalculate Project Schedule";

    protected override string Description => "Works out a project's schedule again: dates, slack, the critical path and phase rollups.";

    protected override IEnumerable<(string Name, JsonSchemaBuilder Schema)> GetPropertyDefinitions(WorkflowActivitySchemaContext context)
    {
        yield return ("Project", Text("The project, by id or number."));
    }
}

internal sealed class AddProjectTaskTaskSchema : ProjectsTaskSchema
{
    public override string Name => nameof(AddProjectTaskTask);

    protected override string DisplayText => "Add Project Task";

    protected override string Description => "Adds a task to a project and works out its schedule again.";

    protected override IEnumerable<(string Name, JsonSchemaBuilder Schema)> GetPropertyDefinitions(WorkflowActivitySchemaContext context)
    {
        yield return ("Project", Text("The project, by id or number."));
        yield return ("Title", Text("The task's title."));
        yield return ("Hours", Text("The hours of working time it takes; 0 adds a milestone."));
    }
}

internal sealed class SetProjectTaskStatusTaskSchema : ProjectsTaskSchema
{
    public override string Name => nameof(SetProjectTaskStatusTask);

    protected override string DisplayText => "Set Project Task Status";

    protected override string Description => "Moves a project task to a status.";

    protected override IEnumerable<(string Name, JsonSchemaBuilder Schema)> GetPropertyDefinitions(WorkflowActivitySchemaContext context)
    {
        yield return ("Task", Text("The task, by id or number."));
        yield return ("Status", Text("NotStarted, InProgress, Blocked, Completed or Cancelled."));
    }
}

internal sealed class AchieveMilestoneTaskSchema : ProjectsTaskSchema
{
    public override string Name => nameof(AchieveMilestoneTask);

    protected override string DisplayText => "Achieve Milestone";

    protected override string Description => "Marks a milestone achieved, once.";

    protected override IEnumerable<(string Name, JsonSchemaBuilder Schema)> GetPropertyDefinitions(WorkflowActivitySchemaContext context)
    {
        yield return ("Task", Text("The milestone, by id or number."));
    }
}

internal sealed class SetProjectTypeActiveTaskSchema : ProjectsTaskSchema
{
    public override string Name => nameof(SetProjectTypeActiveTask);

    protected override string DisplayText => "Set Project Type Active";

    protected override string Description => "Turns a project type on or off.";

    protected override IEnumerable<string> Outcomes => ["Done", "NotFound"];

    protected override IEnumerable<(string Name, JsonSchemaBuilder Schema)> GetPropertyDefinitions(WorkflowActivitySchemaContext context)
    {
        yield return ("ProjectType", Text("The project type, by id or name."));
        yield return ("Active", Text("true to turn the type on, false to turn it off."));
    }
}
