using CrestApps.OrchardCore.Agreements.Models;
using CrestApps.OrchardCore.Agreements.Services;
using CrestApps.OrchardCore.Projects;
using CrestApps.OrchardCore.Projects.Billing;
using CrestApps.OrchardCore.Projects.Core.Services;
using CrestApps.OrchardCore.Projects.Models;
using CrestApps.OrchardCore.Projects.Services;
using CrestApps.OrchardCore.Projects.TimeTracking;
using CrestApps.OrchardCore.Tests.Telephony.Doubles;
using CrestApps.OrchardCore.TimeTracker.Models;
using CrestApps.OrchardCore.TimeTracker.Services;
using Microsoft.Extensions.DependencyInjection;
using Moq;

namespace CrestApps.OrchardCore.Tests.Projects;

/// <summary>
/// Project billing and close blockers: a project with time not approved yet doesn't close without a reason,
/// and an achieved milestone is billed by the project's agreement.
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

    [Fact]
    public async Task AnAchievedMilestone_MakesTheAgreementsMilestoneBillable_AndNoChargeOfItsOwn()
    {
        // Arrange: a fixed-price project whose billing milestone is due on the agreement's second milestone.
        var agreement = new Agreement
        {
            ItemId = "agr-1",
            AccountId = "acme",
            Currency = "USD",
            Milestones = [new AgreementMilestone { Id = "am-1", Name = "Deposit", Amount = 1000m }, new AgreementMilestone { Id = "am-2", Name = "Design", Amount = 5000m }],
        };
        var agreements = new Mock<IAgreementManager>();
        agreements.Setup(manager => manager.FindByIdAsync("agr-1", It.IsAny<CancellationToken>())).ReturnsAsync(agreement);

        var milestones = new Mock<IAgreementMilestoneService>();
        milestones.Setup(service => service.MarkAsync(It.IsAny<string>(), It.IsAny<string>(), It.IsAny<MilestoneStatus>(), It.IsAny<string>(), It.IsAny<CancellationToken>()))
            .ReturnsAsync(new AgreementCommandResult());

        await using var kit = await ProjectsKit.CreateAsync(services => services
            .AddSingleton(agreements.Object)
            .AddSingleton(milestones.Object)
            .AddScoped<ProjectMilestoneBillingService>());
        var project = await kit.AddProjectAsync(item =>
        {
            item.BillingMethod = ProjectBillingMethod.FixedPrice;
            item.AgreementId = "agr-1";
        });
        var milestone = (await kit.AddTaskAsync(project.ItemId, "Design signed off", 0, task => task.BillingTrigger = true)).Value;
        agreement.Milestones[1].DueOn = ProjectTime.SourceRefOf(milestone.ItemId);

        // Act: once before it is achieved, and once after.
        var early = await kit.RunAsync(services => services.GetRequiredService<ProjectMilestoneBillingService>().MarkBillableAsync(milestone.ItemId, TestContext.Current.CancellationToken));
        await kit.RunAsync(services => services.GetRequiredService<IProjectTaskService>().AchieveMilestoneAsync(milestone.ItemId, "pm", TestContext.Current.CancellationToken));
        var achieved = await kit.RunAsync(services => services.GetRequiredService<ProjectMilestoneBillingService>().MarkBillableAsync(milestone.ItemId, TestContext.Current.CancellationToken));

        // Assert
        Assert.False(early);
        Assert.True(achieved);
        milestones.Verify(service => service.MarkAsync("agr-1", "am-2", MilestoneStatus.Billable, null, It.IsAny<CancellationToken>()), Times.Once);
        milestones.VerifyNoOtherCalls();
    }

    [Fact]
    public async Task AReopenedMilestone_IsNotAchievedAnyMore_AndCanBeAchievedAgain()
    {
        // Arrange
        await using var kit = await ProjectsKit.CreateAsync();
        var project = await kit.AddProjectAsync();
        var milestone = (await kit.AddTaskAsync(project.ItemId, "Design signed off", 0, task => task.BillingTrigger = true)).Value;

        // Act: completed by mistake, moved back, and completed later.
        await kit.RunAsync(services => services.GetRequiredService<IProjectTaskService>().SetStatusAsync(milestone.ItemId, ProjectTaskStatus.Completed, "pm", TestContext.Current.CancellationToken));
        var reopened = await kit.RunAsync(services => services.GetRequiredService<IProjectTaskService>().SetStatusAsync(milestone.ItemId, ProjectTaskStatus.InProgress, "pm", TestContext.Current.CancellationToken));
        var achievedWhileOpen = reopened.Value.AchievedUtc;
        var again = await kit.RunAsync(services => services.GetRequiredService<IProjectTaskService>().AchieveMilestoneAsync(milestone.ItemId, "pm", TestContext.Current.CancellationToken));

        // Assert: achieved again, while its observers hear of an achievement once.
        Assert.Null(achievedWhileOpen);
        Assert.Equal(ProjectTaskStatus.Completed, again.Value.Status);
        Assert.NotNull(again.Value.AchievedUtc);
        Assert.Single(kit.Observer.Events, "milestone:Design signed off");
    }

    [Theory]
    [InlineData(300, 300)]
    [InlineData(0, 480)]
    public async Task AReopenedTask_HasItsRemainingWorkAgain(int remaining, int expected)
    {
        // Arrange: 8 hours of work of which some are left, or a task stored before what was left was kept.
        await using var kit = await ProjectsKit.CreateAsync();
        var project = await kit.AddProjectAsync();
        var task = (await kit.AddTaskAsync(project.ItemId, "Configure the firewall", 480, item =>
        {
            item.EstimateMinutes = 480;
            item.RemainingMinutes = remaining;

            if (remaining == 0)
            {
                item.Status = ProjectTaskStatus.Completed;
            }
        })).Value;

        if (remaining == 0)
        {
            await kit.RunAsync(async services =>
            {
                var store = services.GetRequiredService<ProjectTaskStore>();
                var stored = await store.FindByIdAsync(task.ItemId, TestContext.Current.CancellationToken);
                stored.RemainingMinutes = 0;
                await store.UpdateAsync(stored, TestContext.Current.CancellationToken);

                return true;
            });
        }

        // Act
        await kit.RunAsync(services => services.GetRequiredService<IProjectTaskService>().SetStatusAsync(task.ItemId, ProjectTaskStatus.Completed, "pm", TestContext.Current.CancellationToken));
        var reopened = await kit.RunAsync(services => services.GetRequiredService<IProjectTaskService>().SetStatusAsync(task.ItemId, ProjectTaskStatus.InProgress, "pm", TestContext.Current.CancellationToken));

        // Assert: the forecast counts the work again.
        Assert.Equal(expected, reopened.Value.RemainingMinutes);
        Assert.Null(reopened.Value.CompletedUtc);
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
        var check = new ProjectUnbilledCloseCheck(agreements.Object, new PassThroughStringLocalizer<ProjectUnbilledCloseCheck>());

        // Act
        var blockers = await check.GetBlockersAsync(new Project { AgreementId = "agr-1", BillingMethod = ProjectBillingMethod.FixedPrice }, [milestone], TestContext.Current.CancellationToken);

        // Assert
        Assert.Equal(blocking, blockers.Sum(blocker => blocker.Count));
    }
}
