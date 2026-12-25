using CrestApps.OrchardCore.Projects.Api;
using CrestApps.OrchardCore.Projects.Models;
using CrestApps.OrchardCore.Projects.Services;
using CrestApps.OrchardCore.Webhooks;
using Microsoft.Extensions.DependencyInjection;
using OrchardCore.Modules;

namespace CrestApps.OrchardCore.Projects.Webhooks;

/// <summary>
/// Tells webhook subscribers about projects, from the project observers, so a change made on the pages, over the API,
/// by a workflow or by an AI tool raises the same event. Each payload is the project as the API gives it to a caller
/// who may not see money (no budget), with the task, milestone or change order (without its amount) the event is
/// about. An event that happens once for a record (created, closed, a milestone achieved, a change order approved)
/// keeps one id, so a receiver drops a repeat.
/// </summary>
internal sealed class ProjectWebhookObserver : IProjectObserver
{
    private readonly IWebhookPublisher _publisher;

    public ProjectWebhookObserver(IWebhookPublisher publisher)
    {
        _publisher = publisher;
    }

    public Task OnCreatedAsync(Project project, CancellationToken cancellationToken = default)
        => _publisher.PublishAsync(
            ProjectWebhookEvents.Created,
            new { project = ProjectApiModel.From(project) },
            $"evt_project-created_{project.ItemId}",
            cancellationToken);

    public Task OnStatusChangedAsync(Project project, ProjectStatus previous, CancellationToken cancellationToken = default)
        => _publisher.PublishAsync(
            ProjectWebhookEvents.StatusChanged,
            new { project = ProjectApiModel.From(project), previousStatus = previous.ToString() },
            eventId: null,
            cancellationToken);

    public Task OnClosedAsync(Project project, CancellationToken cancellationToken = default)
        => _publisher.PublishAsync(
            ProjectWebhookEvents.Closed,
            new { project = ProjectApiModel.From(project) },
            $"evt_project-closed_{project.ItemId}",
            cancellationToken);

    public Task OnTaskStatusChangedAsync(Project project, ProjectTask task, ProjectTaskStatus previous, CancellationToken cancellationToken = default)
        => _publisher.PublishAsync(
            ProjectWebhookEvents.TaskStatusChanged,
            new { project = ProjectApiModel.From(project), task = ProjectTaskApiModel.From(task), previousStatus = previous.ToString() },
            eventId: null,
            cancellationToken);

    public Task OnTaskRescheduledAsync(Project project, ProjectTask task, CancellationToken cancellationToken = default)
        => _publisher.PublishAsync(
            ProjectWebhookEvents.TaskRescheduled,
            new { project = ProjectApiModel.From(project), task = ProjectTaskApiModel.From(task) },
            eventId: null,
            cancellationToken);

    public Task OnMilestoneAchievedAsync(Project project, ProjectTask milestone, CancellationToken cancellationToken = default)
        => _publisher.PublishAsync(
            ProjectWebhookEvents.MilestoneAchieved,
            new { project = ProjectApiModel.From(project), milestone = ProjectTaskApiModel.From(milestone) },
            $"evt_project-milestone-achieved_{milestone.ItemId}",
            cancellationToken);

    // The share of the budget only: the amounts are the project's money and never leave the site in a webhook. A change
    // order resets the thresholds, so the same share can be reached again and each time is its own event.
    public Task OnBudgetThresholdReachedAsync(Project project, int percent, ProjectBudgetSummary summary, CancellationToken cancellationToken = default)
        => _publisher.PublishAsync(
            ProjectWebhookEvents.BudgetThresholdReached,
            new { project = ProjectApiModel.From(project), percent },
            eventId: null,
            cancellationToken);

    // Approving a change order applies it to the budget in the same step, so the approval is the move to Applied.
    public Task OnChangeOrderChangedAsync(Project project, ChangeOrder changeOrder, CancellationToken cancellationToken = default)
        => changeOrder?.Status == ChangeOrderStatus.Applied
            ? _publisher.PublishAsync(
                ProjectWebhookEvents.ChangeOrderApproved,
                new { project = ProjectApiModel.From(project), changeOrder = ChangeOrderApiModel.From(changeOrder) },
                $"evt_project-change-order-approved_{changeOrder.ItemId}",
                cancellationToken)
            : Task.CompletedTask;
}

/// <summary>
/// Tells webhook subscribers about projects when the Webhooks feature is on: the <c>project.*</c> events.
/// </summary>
[RequireFeatures(WebhooksConstants.Feature.Webhooks)]
public sealed class WebhooksStartup : StartupBase
{
    /// <inheritdoc/>
    public override void ConfigureServices(IServiceCollection services)
    {
        services.AddProjectObserver<ProjectWebhookObserver>();
        services.AddWebhookEvent(ProjectWebhookEvents.Created, "Project created", ProjectWebhookEvents.Group);
        services.AddWebhookEvent(ProjectWebhookEvents.StatusChanged, "Project status changed", ProjectWebhookEvents.Group);
        services.AddWebhookEvent(ProjectWebhookEvents.TaskStatusChanged, "Project task status changed", ProjectWebhookEvents.Group);
        services.AddWebhookEvent(ProjectWebhookEvents.TaskRescheduled, "Project task rescheduled", ProjectWebhookEvents.Group);
        services.AddWebhookEvent(ProjectWebhookEvents.MilestoneAchieved, "Project milestone achieved", ProjectWebhookEvents.Group);
        services.AddWebhookEvent(ProjectWebhookEvents.BudgetThresholdReached, "Project budget threshold reached", ProjectWebhookEvents.Group);
        services.AddWebhookEvent(ProjectWebhookEvents.ChangeOrderApproved, "Project change order approved", ProjectWebhookEvents.Group);
        services.AddWebhookEvent(ProjectWebhookEvents.Closed, "Project closed", ProjectWebhookEvents.Group);
    }
}
