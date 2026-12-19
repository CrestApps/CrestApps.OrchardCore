using CrestApps.Core.Handlers;
using CrestApps.Core.Models;
using CrestApps.OrchardCore.Projects.Models;
using CrestApps.OrchardCore.Projects.Services;
using Microsoft.Extensions.Localization;

namespace CrestApps.OrchardCore.Projects.Workflows;

/// <summary>Starts when a project is created. Input: ProjectId, Number, Name, AccountId, Status.</summary>
public sealed class ProjectCreatedEvent(IStringLocalizer<ProjectCreatedEvent> stringLocalizer) : ProjectsEventActivity(stringLocalizer)
{
    /// <inheritdoc/>
    public override string Name => nameof(ProjectCreatedEvent);

    /// <inheritdoc/>
    public override LocalizedString DisplayText => S["Project Created"];
}

/// <summary>Starts when a project is saved. Input: ProjectId, Number, Name, AccountId, Status.</summary>
public sealed class ProjectUpdatedEvent(IStringLocalizer<ProjectUpdatedEvent> stringLocalizer) : ProjectsEventActivity(stringLocalizer)
{
    /// <inheritdoc/>
    public override string Name => nameof(ProjectUpdatedEvent);

    /// <inheritdoc/>
    public override LocalizedString DisplayText => S["Project Updated"];
}

/// <summary>Starts when a project is deleted. Input: ProjectId, Number, Name, AccountId, Status.</summary>
public sealed class ProjectDeletedEvent(IStringLocalizer<ProjectDeletedEvent> stringLocalizer) : ProjectsEventActivity(stringLocalizer)
{
    /// <inheritdoc/>
    public override string Name => nameof(ProjectDeletedEvent);

    /// <inheritdoc/>
    public override LocalizedString DisplayText => S["Project Deleted"];
}

/// <summary>Starts when a project's status changes. Input: ProjectId, Number, Name, Status, PreviousStatus.</summary>
public sealed class ProjectStatusChangedEvent(IStringLocalizer<ProjectStatusChangedEvent> stringLocalizer) : ProjectsEventActivity(stringLocalizer)
{
    /// <inheritdoc/>
    public override string Name => nameof(ProjectStatusChangedEvent);

    /// <inheritdoc/>
    public override LocalizedString DisplayText => S["Project Status Changed"];
}

/// <summary>Starts when a project is closed. Input: ProjectId, Number, Name, CloseOverrideReason.</summary>
public sealed class ProjectClosedEvent(IStringLocalizer<ProjectClosedEvent> stringLocalizer) : ProjectsEventActivity(stringLocalizer)
{
    /// <inheritdoc/>
    public override string Name => nameof(ProjectClosedEvent);

    /// <inheritdoc/>
    public override LocalizedString DisplayText => S["Project Closed"];
}

/// <summary>Starts when a task is added to a project. Input: ProjectId, TaskId, Number, Title, Status, AssigneeUserId.</summary>
public sealed class ProjectTaskCreatedEvent(IStringLocalizer<ProjectTaskCreatedEvent> stringLocalizer) : ProjectsEventActivity(stringLocalizer)
{
    /// <inheritdoc/>
    public override string Name => nameof(ProjectTaskCreatedEvent);

    /// <inheritdoc/>
    public override LocalizedString DisplayText => S["Project Task Created"];
}

/// <summary>Starts when a project task is saved. Input: ProjectId, TaskId, Number, Title, Status, AssigneeUserId.</summary>
public sealed class ProjectTaskUpdatedEvent(IStringLocalizer<ProjectTaskUpdatedEvent> stringLocalizer) : ProjectsEventActivity(stringLocalizer)
{
    /// <inheritdoc/>
    public override string Name => nameof(ProjectTaskUpdatedEvent);

    /// <inheritdoc/>
    public override LocalizedString DisplayText => S["Project Task Updated"];
}

/// <summary>Starts when a project task is deleted. Input: ProjectId, TaskId, Number, Title, Status, AssigneeUserId.</summary>
public sealed class ProjectTaskDeletedEvent(IStringLocalizer<ProjectTaskDeletedEvent> stringLocalizer) : ProjectsEventActivity(stringLocalizer)
{
    /// <inheritdoc/>
    public override string Name => nameof(ProjectTaskDeletedEvent);

    /// <inheritdoc/>
    public override LocalizedString DisplayText => S["Project Task Deleted"];
}

/// <summary>Starts when a project task's status changes. Input: ProjectId, TaskId, Number, Title, Status, PreviousStatus.</summary>
public sealed class ProjectTaskStatusChangedEvent(IStringLocalizer<ProjectTaskStatusChangedEvent> stringLocalizer) : ProjectsEventActivity(stringLocalizer)
{
    /// <inheritdoc/>
    public override string Name => nameof(ProjectTaskStatusChangedEvent);

    /// <inheritdoc/>
    public override LocalizedString DisplayText => S["Project Task Status Changed"];
}

/// <summary>Starts when a recalculation moves a task's dates. Input: ProjectId, TaskId, Number, Title, StartUtc, FinishUtc, Critical.</summary>
public sealed class ProjectTaskRescheduledEvent(IStringLocalizer<ProjectTaskRescheduledEvent> stringLocalizer) : ProjectsEventActivity(stringLocalizer)
{
    /// <inheritdoc/>
    public override string Name => nameof(ProjectTaskRescheduledEvent);

    /// <inheritdoc/>
    public override LocalizedString DisplayText => S["Project Task Rescheduled"];
}

/// <summary>Starts once when a milestone is achieved. Input: ProjectId, TaskId, Number, Title, AchievedUtc, BillingTrigger.</summary>
public sealed class MilestoneAchievedEvent(IStringLocalizer<MilestoneAchievedEvent> stringLocalizer) : ProjectsEventActivity(stringLocalizer)
{
    /// <inheritdoc/>
    public override string Name => nameof(MilestoneAchievedEvent);

    /// <inheritdoc/>
    public override LocalizedString DisplayText => S["Milestone Achieved"];
}

/// <summary>Starts when a project type is added, changed or removed. Input: ProjectTypeId, Name, Active, Change.</summary>
public sealed class ProjectTypeChangedEvent(IStringLocalizer<ProjectTypeChangedEvent> stringLocalizer) : ProjectsEventActivity(stringLocalizer)
{
    /// <inheritdoc/>
    public override string Name => nameof(ProjectTypeChangedEvent);

    /// <inheritdoc/>
    public override LocalizedString DisplayText => S["Project Type Changed"];
}

/// <summary>
/// Starts the project events of the project life cycle once each change is saved.
/// </summary>
internal sealed class ProjectWorkflowObserver : IProjectObserver
{
    public Task OnStatusChangedAsync(Project project, ProjectStatus previous, CancellationToken cancellationToken = default)
    {
        var input = ProjectWorkflowInput.Of(project);

        input["PreviousStatus"] = previous.ToString();
        ProjectsWorkflowTrigger.Trigger(nameof(ProjectStatusChangedEvent), input, project.ItemId);

        return Task.CompletedTask;
    }

    public Task OnClosedAsync(Project project, CancellationToken cancellationToken = default)
    {
        var input = ProjectWorkflowInput.Of(project);

        input["CloseOverrideReason"] = project.CloseOverrideReason;
        ProjectsWorkflowTrigger.Trigger(nameof(ProjectClosedEvent), input, project.ItemId);

        return Task.CompletedTask;
    }

    public Task OnTaskStatusChangedAsync(Project project, ProjectTask task, ProjectTaskStatus previous, CancellationToken cancellationToken = default)
    {
        var input = ProjectWorkflowInput.Of(task);

        input["PreviousStatus"] = previous.ToString();
        ProjectsWorkflowTrigger.Trigger(nameof(ProjectTaskStatusChangedEvent), input, task.ItemId);

        return Task.CompletedTask;
    }

    public Task OnTaskRescheduledAsync(Project project, ProjectTask task, CancellationToken cancellationToken = default)
    {
        var input = ProjectWorkflowInput.Of(task);

        input["StartUtc"] = task.StartUtc;
        input["FinishUtc"] = task.FinishUtc;
        input["Critical"] = task.Critical;
        ProjectsWorkflowTrigger.Trigger(nameof(ProjectTaskRescheduledEvent), input, task.ItemId);

        return Task.CompletedTask;
    }

    public Task OnMilestoneAchievedAsync(Project project, ProjectTask milestone, CancellationToken cancellationToken = default)
    {
        var input = ProjectWorkflowInput.Of(milestone);

        input["AchievedUtc"] = milestone.AchievedUtc;
        input["BillingTrigger"] = milestone.BillingTrigger;
        ProjectsWorkflowTrigger.Trigger(nameof(MilestoneAchievedEvent), input, milestone.ItemId);

        return Task.CompletedTask;
    }
}

/// <summary>
/// Starts the created, updated and deleted events of projects, whoever saved them (the editor, a recipe, a service).
/// </summary>
internal sealed class ProjectWorkflowHandler : CatalogEntryHandlerBase<Project>
{
    public override Task CreatedAsync(CreatedContext<Project> context, CancellationToken cancellationToken = default)
        => Trigger(nameof(ProjectCreatedEvent), context.Model);

    public override Task UpdatedAsync(UpdatedContext<Project> context, CancellationToken cancellationToken = default)
        => Trigger(nameof(ProjectUpdatedEvent), context.Model);

    public override Task DeletedAsync(DeletedContext<Project> context, CancellationToken cancellationToken = default)
        => Trigger(nameof(ProjectDeletedEvent), context.Model);

    private static Task Trigger(string eventName, Project project)
    {
        ProjectsWorkflowTrigger.Trigger(eventName, ProjectWorkflowInput.Of(project), project.ItemId);

        return Task.CompletedTask;
    }
}

/// <summary>
/// Starts the created, updated and deleted events of project tasks.
/// </summary>
internal sealed class ProjectTaskWorkflowHandler : CatalogEntryHandlerBase<ProjectTask>
{
    public override Task CreatedAsync(CreatedContext<ProjectTask> context, CancellationToken cancellationToken = default)
        => Trigger(nameof(ProjectTaskCreatedEvent), context.Model);

    public override Task UpdatedAsync(UpdatedContext<ProjectTask> context, CancellationToken cancellationToken = default)
        => Trigger(nameof(ProjectTaskUpdatedEvent), context.Model);

    public override Task DeletedAsync(DeletedContext<ProjectTask> context, CancellationToken cancellationToken = default)
        => Trigger(nameof(ProjectTaskDeletedEvent), context.Model);

    private static Task Trigger(string eventName, ProjectTask task)
    {
        ProjectsWorkflowTrigger.Trigger(eventName, ProjectWorkflowInput.Of(task), task.ItemId);

        return Task.CompletedTask;
    }
}

/// <summary>
/// Starts <see cref="ProjectTypeChangedEvent"/> after a project type is saved or removed.
/// </summary>
internal sealed class ProjectTypeWorkflowHandler : CatalogEntryHandlerBase<ProjectType>
{
    public override Task CreatedAsync(CreatedContext<ProjectType> context, CancellationToken cancellationToken = default)
        => Trigger(context.Model, "Created");

    public override Task UpdatedAsync(UpdatedContext<ProjectType> context, CancellationToken cancellationToken = default)
        => Trigger(context.Model, "Updated");

    public override Task DeletedAsync(DeletedContext<ProjectType> context, CancellationToken cancellationToken = default)
        => Trigger(context.Model, "Deleted");

    private static Task Trigger(ProjectType type, string change)
    {
        ProjectsWorkflowTrigger.Trigger(nameof(ProjectTypeChangedEvent), new Dictionary<string, object>
        {
            ["ProjectTypeId"] = type.ItemId,
            ["Name"] = type.Name,
            ["Active"] = type.Active,
            ["Change"] = change,
        }, type.ItemId);

        return Task.CompletedTask;
    }
}

/// <summary>
/// The input the project events start workflows with: ids and the fields that describe the record, never money.
/// </summary>
internal static class ProjectWorkflowInput
{
    public static Dictionary<string, object> Of(Project project)
        => new()
        {
            ["ProjectId"] = project.ItemId,
            ["Number"] = project.Number,
            ["Name"] = project.Name,
            ["AccountId"] = project.AccountId,
            ["ManagerUserId"] = project.ManagerUserId,
            ["Status"] = project.Status.ToString(),
        };

    public static Dictionary<string, object> Of(ProjectTask task)
        => new()
        {
            ["ProjectId"] = task.ProjectId,
            ["TaskId"] = task.ItemId,
            ["Number"] = task.Number,
            ["Title"] = task.Title,
            ["Status"] = task.Status.ToString(),
            ["AssigneeUserId"] = task.AssigneeUserId,
            ["IsMilestone"] = task.IsMilestone,
        };
}
