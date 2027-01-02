using System.Text.Json;
using System.Text.Json.Nodes;
using CrestApps.OrchardCore.Projects.Api;
using CrestApps.OrchardCore.Projects.Models;
using CrestApps.OrchardCore.Projects.Services;
using CrestApps.OrchardCore.Projects.Webhooks;
using CrestApps.OrchardCore.Webhooks;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.Options;

namespace CrestApps.OrchardCore.Tests.Projects;

/// <summary>
/// The <c>project.*</c> webhooks: each project observer call publishes its event once, with the project as the API gives
/// it to a caller who may not see money, the record the event is about, and an id that stays the same for an event that
/// happens once; a change order is told only when it is approved (applied), never with its amount; and the Webhooks
/// startup declares every event under the Projects group.
/// </summary>
public sealed class ProjectWebhookObserverTests
{
    [Fact]
    public async Task EachObserverCall_PublishesItsEventOnce_WithThePayload()
    {
        // Arrange
        var publisher = new RecordingPublisher();
        var observer = new ProjectWebhookObserver(publisher);
        var project = NewProject();
        var task = new ProjectTask { ItemId = "t1", ProjectId = "p1", Number = "T-00001", Title = "Move racks", DurationMinutes = 480, Status = ProjectTaskStatus.Completed };
        var milestone = new ProjectTask { ItemId = "m1", ProjectId = "p1", Number = "T-00002", Title = "Racks live", DurationMinutes = 0, Status = ProjectTaskStatus.Completed };
        var summary = new ProjectBudgetSummary { PlannedAmount = 1000m, ActualAmount = 820m };

        // Act
        await observer.OnCreatedAsync(project, TestContext.Current.CancellationToken);
        await observer.OnStatusChangedAsync(project, ProjectStatus.Planning, TestContext.Current.CancellationToken);
        await observer.OnTaskStatusChangedAsync(project, task, ProjectTaskStatus.InProgress, TestContext.Current.CancellationToken);
        await observer.OnTaskRescheduledAsync(project, task, TestContext.Current.CancellationToken);
        await observer.OnMilestoneAchievedAsync(project, milestone, TestContext.Current.CancellationToken);
        await observer.OnBudgetThresholdReachedAsync(project, 80, summary, TestContext.Current.CancellationToken);
        await observer.OnChangeOrderChangedAsync(project, NewChangeOrder(ChangeOrderStatus.Applied), TestContext.Current.CancellationToken);
        await observer.OnClosedAsync(project, TestContext.Current.CancellationToken);

        // Assert
        Assert.Equal(
            [
                ProjectWebhookEvents.Created,
                ProjectWebhookEvents.StatusChanged,
                ProjectWebhookEvents.TaskStatusChanged,
                ProjectWebhookEvents.TaskRescheduled,
                ProjectWebhookEvents.MilestoneAchieved,
                ProjectWebhookEvents.BudgetThresholdReached,
                ProjectWebhookEvents.ChangeOrderApproved,
                ProjectWebhookEvents.Closed,
            ],
            publisher.Events.Select(published => published.Name));

        Assert.Equal("evt_project-created_p1", publisher.Single(ProjectWebhookEvents.Created).EventId);
        Assert.Equal("evt_project-closed_p1", publisher.Single(ProjectWebhookEvents.Closed).EventId);
        Assert.Equal("evt_project-milestone-achieved_m1", publisher.Single(ProjectWebhookEvents.MilestoneAchieved).EventId);
        Assert.Equal("evt_project-change-order-approved_co1", publisher.Single(ProjectWebhookEvents.ChangeOrderApproved).EventId);

        // Events that can happen again for the same record get a new id each time.
        Assert.Null(publisher.Single(ProjectWebhookEvents.StatusChanged).EventId);
        Assert.Null(publisher.Single(ProjectWebhookEvents.TaskStatusChanged).EventId);
        Assert.Null(publisher.Single(ProjectWebhookEvents.TaskRescheduled).EventId);
        Assert.Null(publisher.Single(ProjectWebhookEvents.BudgetThresholdReached).EventId);

        var created = publisher.Single(ProjectWebhookEvents.Created).Data;
        Assert.Equal("p1", created["project"]["id"].GetValue<string>());
        Assert.Equal("PRJ-00001", created["project"]["number"].GetValue<string>());
        Assert.Equal("2027-01-04", created["project"]["startDate"].GetValue<string>());

        Assert.Equal("Planning", publisher.Single(ProjectWebhookEvents.StatusChanged).Data["previousStatus"].GetValue<string>());

        var taskChanged = publisher.Single(ProjectWebhookEvents.TaskStatusChanged).Data;
        Assert.Equal("t1", taskChanged["task"]["id"].GetValue<string>());
        Assert.Equal("Completed", taskChanged["task"]["status"].GetValue<string>());
        Assert.Equal("InProgress", taskChanged["previousStatus"].GetValue<string>());

        Assert.Equal("t1", publisher.Single(ProjectWebhookEvents.TaskRescheduled).Data["task"]["id"].GetValue<string>());
        Assert.True(publisher.Single(ProjectWebhookEvents.MilestoneAchieved).Data["milestone"]["isMilestone"].GetValue<bool>());
        Assert.Equal(80, publisher.Single(ProjectWebhookEvents.BudgetThresholdReached).Data["percent"].GetValue<int>());

        var approved = publisher.Single(ProjectWebhookEvents.ChangeOrderApproved).Data["changeOrder"];
        Assert.Equal("CO-00001", approved["number"].GetValue<string>());
        Assert.Equal(90, approved["effortDeltaMinutes"].GetValue<int>());
    }

    [Fact]
    public async Task NoPayload_CarriesMoney()
    {
        // Arrange
        var publisher = new RecordingPublisher();
        var observer = new ProjectWebhookObserver(publisher);
        var project = NewProject();

        // Act
        await observer.OnCreatedAsync(project, TestContext.Current.CancellationToken);
        await observer.OnBudgetThresholdReachedAsync(project, 100, new ProjectBudgetSummary { PlannedAmount = 1000m, ActualAmount = 1000m, ForecastAmount = 1300m }, TestContext.Current.CancellationToken);
        await observer.OnChangeOrderChangedAsync(project, NewChangeOrder(ChangeOrderStatus.Applied), TestContext.Current.CancellationToken);

        // Assert
        Assert.All(publisher.Events, published =>
        {
            Assert.Null(published.Data["project"]["budget"]);
            Assert.DoesNotContain("amount", published.Json, StringComparison.OrdinalIgnoreCase);
            Assert.DoesNotContain("1000", published.Json, StringComparison.Ordinal);
            Assert.DoesNotContain("1300", published.Json, StringComparison.Ordinal);
            Assert.DoesNotContain("4500", published.Json, StringComparison.Ordinal);
        });
    }

    [Theory]
    [InlineData(ChangeOrderStatus.Draft)]
    [InlineData(ChangeOrderStatus.Submitted)]
    [InlineData(ChangeOrderStatus.Approved)]
    [InlineData(ChangeOrderStatus.Rejected)]
    public async Task AChangeOrder_IsToldOnlyOnceApplied(ChangeOrderStatus status)
    {
        // Arrange
        var publisher = new RecordingPublisher();

        // Act
        await new ProjectWebhookObserver(publisher).OnChangeOrderChangedAsync(NewProject(), NewChangeOrder(status), TestContext.Current.CancellationToken);

        // Assert
        Assert.Empty(publisher.Events);
    }

    [Fact]
    public void TheWebhooksStartup_DeclaresEveryProjectEvent_AndTheObserver()
    {
        // Arrange
        var services = new ServiceCollection();

        // Act
        new WebhooksStartup().ConfigureServices(services);
        using var provider = services.BuildServiceProvider();
        var events = provider.GetRequiredService<IOptions<WebhookEventOptions>>().Value.Events;

        // Assert
        Assert.Equal(
            [
                ProjectWebhookEvents.Created,
                ProjectWebhookEvents.StatusChanged,
                ProjectWebhookEvents.TaskStatusChanged,
                ProjectWebhookEvents.TaskRescheduled,
                ProjectWebhookEvents.MilestoneAchieved,
                ProjectWebhookEvents.BudgetThresholdReached,
                ProjectWebhookEvents.ChangeOrderApproved,
                ProjectWebhookEvents.Closed,
            ],
            events.Select(descriptor => descriptor.Name));
        Assert.All(events, descriptor => Assert.Equal(ProjectWebhookEvents.Group, descriptor.Group));
        Assert.Contains(services, descriptor => descriptor.ServiceType == typeof(IProjectObserver) && descriptor.ImplementationType == typeof(ProjectWebhookObserver));
    }

    [Fact]
    public void TheApiModel_HasTheBudget_OnlyWhenAsked()
    {
        // Arrange
        var project = NewProject();

        // Act
        var without = ProjectApiModel.From(project);
        var with = ProjectApiModel.From(project, includeBudget: true);

        // Assert
        Assert.Null(without.Budget);
        Assert.Equal(4500m, with.Budget.PlannedAmount);
        Assert.Equal(40m, with.Budget.PlannedHours);
        Assert.Equal("Labor", Assert.Single(with.Budget.Lines).Category);
    }

    private static Project NewProject()
        => new()
        {
            ItemId = "p1",
            Number = "PRJ-00001",
            Name = "Data centre move",
            Status = ProjectStatus.Active,
            StartDate = new DateOnly(2027, 1, 4),
            Currency = "USD",
            BudgetLines = [new ProjectBudgetLine { Id = "b1", Category = ProjectCostCategory.Labor, Hours = 40, Amount = 4500m }],
            Team = [new ProjectMember { UserId = "u1", WorkRoleId = "engineer" }],
        };

    private static ChangeOrder NewChangeOrder(ChangeOrderStatus status)
        => new()
        {
            ItemId = "co1",
            ProjectId = "p1",
            Number = "CO-00001",
            Title = "Extra cabling",
            Category = ProjectCostCategory.Labor,
            EffortDeltaMinutes = 90,
            AmountDelta = 4500m,
            Status = status,
        };

    private sealed record Published(string Name, string EventId, string Json)
    {
        public JsonNode Data => JsonNode.Parse(Json);
    }

    private sealed class RecordingPublisher : IWebhookPublisher
    {
        public List<Published> Events { get; } = [];

        public Published Single(string name)
            => Assert.Single(Events, published => published.Name == name);

        public Task PublishAsync(string eventName, object payload, string eventId, CancellationToken cancellationToken = default)
        {
            // Serialized as the publisher sends it.
            Events.Add(new Published(eventName, eventId, JsonSerializer.Serialize(payload, JsonSerializerOptions.Web)));

            return Task.CompletedTask;
        }
    }
}
