using CrestApps.OrchardCore.Agreements.Models;
using CrestApps.OrchardCore.Agreements.Services;
using CrestApps.OrchardCore.Projects;
using CrestApps.OrchardCore.Projects.Billing;
using CrestApps.OrchardCore.Projects.Models;
using CrestApps.OrchardCore.Projects.Services;
using CrestApps.OrchardCore.Projects.TimeTracking;
using CrestApps.OrchardCore.TimeTracker.Models;
using CrestApps.OrchardCore.TimeTracker.Services;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.Localization;
using Moq;

namespace CrestApps.OrchardCore.Tests.Projects;

/// <summary>
/// Project billing and close blockers (WP09-T06): a project with time not approved yet doesn't close without a reason,
/// and neither does one whose billable milestones are not on an invoice.
/// </summary>
public sealed class ProjectBillingTests
{
    [Fact]
    public async Task Close_WithUnapprovedTime_Blocked()
    {
        // Arrange
        var entries = new List<TimeEntry>();
        var time = new Mock<ITimeTrackerService>();

        time.Setup(service => service.ListAsync(It.IsAny<TimeEntryQuery>(), It.IsAny<CancellationToken>()))
            .ReturnsAsync((TimeEntryQuery query, CancellationToken _) => [.. entries.Where(entry => query.SourceRefs.Contains(entry.SourceRef))]);

        await using var kit = await ProjectsKit.CreateAsync(services => services
            .AddSingleton(time.Object)
            .AddSingleton(Mock.Of<ITimeApprovalService>())
            .AddProjectCloseCheck<ProjectUnapprovedTimeCloseCheck>());
        var project = await kit.AddProjectAsync();
        var task = (await kit.AddTaskAsync(project.ItemId, "Build", 480)).Value;

        await kit.RunAsync(services => services.GetRequiredService<IProjectTaskService>().SetStatusAsync(task.ItemId, ProjectTaskStatus.Completed, "pm", TestContext.Current.CancellationToken));
        await kit.RunAsync(services => services.GetRequiredService<IProjectService>().ChangeStatusAsync(project.ItemId, ProjectStatus.Active, "pm", TestContext.Current.CancellationToken));
        await kit.RunAsync(services => services.GetRequiredService<IProjectService>().ChangeStatusAsync(project.ItemId, ProjectStatus.Completed, "pm", TestContext.Current.CancellationToken));

        entries.Add(new TimeEntry
        {
            ItemId = "e1",
            Source = ProjectsConstants.TimeSource,
            SourceRef = ProjectTime.SourceRefOf(task.ItemId),
            StartUtc = new DateTime(2026, 12, 7, 14, 0, 0, DateTimeKind.Utc),
            EndUtc = new DateTime(2026, 12, 7, 16, 0, 0, DateTimeKind.Utc),
            ApprovalState = TimeEntryApprovalState.Submitted,
        });

        // Act
        var blockers = await kit.RunAsync(services => services.GetRequiredService<IProjectService>().GetCloseBlockersAsync(project.ItemId, TestContext.Current.CancellationToken));
        var refused = await kit.RunAsync(services => services.GetRequiredService<IProjectService>().CloseAsync(project.ItemId, " ", "pm", TestContext.Current.CancellationToken));

        entries[0].ApprovalState = TimeEntryApprovalState.Approved;

        var closed = await kit.RunAsync(services => services.GetRequiredService<IProjectService>().CloseAsync(project.ItemId, null, "pm", TestContext.Current.CancellationToken));

        // Assert
        var blocker = Assert.Single(blockers);
        Assert.Equal((ProjectsConstants.CloseBlockers.UnapprovedTime, 1), (blocker.Code, blocker.Count));
        Assert.False(refused.Succeeded);
        Assert.True(closed.Succeeded, string.Join(" ", closed.Errors));
        Assert.Equal(ProjectStatus.Closed, closed.Value.Status);
        Assert.Null(closed.Value.CloseOverrideReason);
    }

    [Fact]
    public async Task Close_WithAnAchievedMilestoneNotBilled_Blocked()
    {
        // Arrange: a fixed-price project whose billing milestone was achieved, but whose agreement milestone is still
        // pending (billing it failed or the agreement was busy).
        var agreement = new Agreement
        {
            ItemId = "agr-1",
            AccountId = "acme",
            Currency = "USD",
            Milestones = [new AgreementMilestone { Id = "am-1", Name = "Design", Amount = 5000m }],
        };
        var agreements = new Mock<IAgreementManager>();
        agreements.Setup(manager => manager.FindByIdAsync("agr-1", It.IsAny<CancellationToken>())).ReturnsAsync(agreement);

        await using var kit = await ProjectsKit.CreateAsync(services => services
            .AddSingleton(agreements.Object)
            .AddProjectCloseCheck<ProjectUnbilledCloseCheck>());
        var project = await kit.AddProjectAsync(item =>
        {
            item.BillingMethod = ProjectBillingMethod.FixedPrice;
            item.AgreementId = "agr-1";
        });
        var milestone = (await kit.AddTaskAsync(project.ItemId, "Design signed off", 0, task =>
            task.BillingTrigger = true)).Value;
        agreement.Milestones[0].DueOn = ProjectTime.SourceRefOf(milestone.ItemId);

        await kit.RunAsync(services => services.GetRequiredService<IProjectTaskService>().AchieveMilestoneAsync(milestone.ItemId, "pm", TestContext.Current.CancellationToken));
        await kit.RunAsync(services => services.GetRequiredService<IProjectService>().ChangeStatusAsync(project.ItemId, ProjectStatus.Active, "pm", TestContext.Current.CancellationToken));
        await kit.RunAsync(services => services.GetRequiredService<IProjectService>().ChangeStatusAsync(project.ItemId, ProjectStatus.Completed, "pm", TestContext.Current.CancellationToken));

        // Act
        var blockers = await kit.RunAsync(services => services.GetRequiredService<IProjectService>().GetCloseBlockersAsync(project.ItemId, TestContext.Current.CancellationToken));
        var refused = await kit.RunAsync(services => services.GetRequiredService<IProjectService>().CloseAsync(project.ItemId, null, "pm", TestContext.Current.CancellationToken));

        // Assert: the project can't close while the achieved milestone is not billed.
        var blocker = Assert.Single(blockers);
        Assert.Equal((ProjectsConstants.CloseBlockers.UnbilledItems, 1), (blocker.Code, blocker.Count));
        Assert.False(refused.Succeeded);
    }

    [Theory]
    [InlineData(MilestoneStatus.Billable, 5000, 1)]
    [InlineData(MilestoneStatus.Billable, 0, 0)]
    [InlineData(MilestoneStatus.Billed, 5000, 0)]
    public async Task Close_WaitsForABillableMilestoneToBeOnAnInvoice(MilestoneStatus status, int amount, int blocking)
    {
        // Arrange
        var milestone = new ProjectTask { ItemId = "task-1", DurationMinutes = 0, BillingTrigger = true, AchievedUtc = new DateTime(2026, 12, 1, 12, 0, 0, DateTimeKind.Utc) };
        var agreements = new Mock<IAgreementManager>();
        agreements.Setup(manager => manager.FindByIdAsync("agr-1", It.IsAny<CancellationToken>())).ReturnsAsync(new Agreement
        {
            ItemId = "agr-1",
            Milestones = [new AgreementMilestone { Id = "am-1", Name = "Design", Amount = amount, Status = status, DueOn = ProjectTime.SourceRefOf(milestone.ItemId) }],
        });
        var localizer = new Mock<IStringLocalizer<ProjectUnbilledCloseCheck>>();
        localizer.Setup(value => value[It.IsAny<string>(), It.IsAny<object[]>()]).Returns((string name, object[] _) => new LocalizedString(name, name));
        var check = new ProjectUnbilledCloseCheck(agreements.Object, localizer.Object);

        // Act
        var blockers = await check.GetBlockersAsync(new Project { AgreementId = "agr-1", BillingMethod = ProjectBillingMethod.FixedPrice }, [milestone], TestContext.Current.CancellationToken);

        // Assert
        Assert.Equal(blocking, blockers.Sum(blocker => blocker.Count));
    }
}
