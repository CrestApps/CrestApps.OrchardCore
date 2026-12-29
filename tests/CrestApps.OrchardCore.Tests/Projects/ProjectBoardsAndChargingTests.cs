using CrestApps.OrchardCore.Agreements;
using CrestApps.OrchardCore.Agreements.Models;
using CrestApps.OrchardCore.Agreements.Services;
using CrestApps.OrchardCore.Boards.Models;
using CrestApps.OrchardCore.Projects;
using CrestApps.OrchardCore.Projects.Boards;
using CrestApps.OrchardCore.Projects.Core.Services;
using CrestApps.OrchardCore.Projects.Models;
using CrestApps.OrchardCore.Projects.Services;
using CrestApps.OrchardCore.Projects.TimeTracking;
using CrestApps.OrchardCore.Records;
using CrestApps.OrchardCore.TimeTracker.Models;
using CrestApps.OrchardCore.Tests.Doubles;
using Microsoft.Extensions.DependencyInjection;
using Moq;

namespace CrestApps.OrchardCore.Tests.Projects;

/// <summary>
/// The task board and the time charge resolver (WP09-T05): a board move goes through the task service and never writes
/// a status itself; cards are only the tasks of the viewer's projects; time on a project task is charged to the
/// project's agreement, else to the agreement that covers its account's work.
/// </summary>
public sealed class ProjectBoardsAndChargingTests
{
    [Fact]
    public async Task TaskBoard_MoveCallsTaskService()
    {
        // Arrange
        await using var kit = await ProjectsKit.CreateAsync();
        var project = await kit.AddProjectAsync(project => project.ManagerUserId = "pm");
        var task = (await kit.AddTaskAsync(project.ItemId, "Install", 480)).Value;
        var service = new Mock<IProjectTaskService>();

        service.Setup(value => value.SetStatusAsync(task.ItemId, ProjectTaskStatus.InProgress, It.IsAny<string>(), It.IsAny<CancellationToken>()))
            .ReturnsAsync(ProjectResult<ProjectTask>.Success(task));

        // Act
        var result = await kit.RunAsync(services => Source(services, service.Object).MoveAsync(new BoardSourceMove
        {
            CardId = task.ItemId,
            StatusId = nameof(ProjectTaskStatus.InProgress),
        }, ProjectsKit.User("pm", ProjectsPermissions.ViewOwnProjects), TestContext.Current.CancellationToken));

        // Assert
        Assert.True(result.Succeeded, string.Join(" ", result.Errors));
        service.Verify(value => value.SetStatusAsync(task.ItemId, ProjectTaskStatus.InProgress, It.IsAny<string>(), It.IsAny<CancellationToken>()), Times.Once);
    }

    [Fact]
    public async Task TaskBoard_SomeoneElsesTask_MoveRefused()
    {
        // Arrange
        await using var kit = await ProjectsKit.CreateAsync();
        var project = await kit.AddProjectAsync(project => project.Team = [new ProjectMember { UserId = "tech" }]);
        var task = (await kit.AddTaskAsync(project.ItemId, "Install", 480, task => task.AssigneeUserId = "other")).Value;
        var service = new Mock<IProjectTaskService>();

        // Act
        var result = await kit.RunAsync(services => Source(services, service.Object).MoveAsync(new BoardSourceMove
        {
            CardId = task.ItemId,
            StatusId = nameof(ProjectTaskStatus.Completed),
        }, ProjectsKit.User("tech", ProjectsPermissions.ViewOwnProjects), TestContext.Current.CancellationToken));

        // Assert
        Assert.False(result.Succeeded);
        service.Verify(value => value.SetStatusAsync(It.IsAny<string>(), It.IsAny<ProjectTaskStatus>(), It.IsAny<string>(), It.IsAny<CancellationToken>()), Times.Never);
    }

    [Fact]
    public async Task TaskBoard_Cards_OnlyTheViewersProjects()
    {
        // Arrange
        await using var kit = await ProjectsKit.CreateAsync();
        var mine = await kit.AddProjectAsync(project => project.ManagerUserId = "pm");
        var other = await kit.AddProjectAsync(project => project.ManagerUserId = "someone");

        await kit.AddTaskAsync(mine.ItemId, "Mine", 480);
        await kit.AddTaskAsync(other.ItemId, "Theirs", 480);

        // Act
        var page = await kit.RunAsync(services => Source(services, services.GetRequiredService<IProjectTaskService>()).GetCardsAsync(new BoardCardQuery
        {
            StatusIds = [nameof(ProjectTaskStatus.NotStarted)],
        }, ProjectsKit.User("pm", ProjectsPermissions.ViewOwnProjects), TestContext.Current.CancellationToken));

        // Assert
        Assert.Equal(["Mine"], page.Cards.Select(card => card.Title));
    }

    [Fact]
    public async Task ProjectTaskTime_ChargedToProjectAgreement()
    {
        // Arrange
        var coverage = new Mock<IAgreementCoverageService>();

        coverage.Setup(service => service.ResolveAsync(It.IsAny<CoverageRequest>(), It.IsAny<CancellationToken>()))
            .ReturnsAsync((CoverageRequest request, CancellationToken _) => new CoverageDecision { AgreementId = request.AccountId == "acc-acme" ? "agr-umbrella" : null });

        var agreements = new Mock<IAgreementManager>();

        agreements.Setup(manager => manager.FindByIdAsync(It.IsAny<string>(), It.IsAny<CancellationToken>()))
            .ReturnsAsync((string id, CancellationToken _) => id == "agr-gone" ? null : new Agreement { ItemId = id, AccountId = id == "agr-other" ? "acc-other" : "acc-acme" });

        await using var kit = await ProjectsKit.CreateAsync();
        var withAgreement = await kit.AddProjectAsync(project => (project.AccountId, project.AgreementId) = ("acc-acme", "agr-fixed"));
        var ofAnotherAccount = await kit.AddProjectAsync(project => (project.AccountId, project.AgreementId) = ("acc-acme", "agr-other"));
        var ofAnotherAccountNotCovered = await kit.AddProjectAsync(project => (project.AccountId, project.AgreementId) = ("acc-third", "agr-other"));
        var withoutAccount = await kit.AddProjectAsync(project => project.AgreementId = "agr-other");
        var withRemovedAgreement = await kit.AddProjectAsync(project => (project.AccountId, project.AgreementId) = ("acc-acme", "agr-gone"));
        var covered = await kit.AddProjectAsync(project => project.AccountId = "acc-acme");
        var internalProject = await kit.AddProjectAsync();
        var a = (await kit.AddTaskAsync(withAgreement.ItemId, "A", 480)).Value;
        var b = (await kit.AddTaskAsync(covered.ItemId, "B", 480)).Value;
        var c = (await kit.AddTaskAsync(internalProject.ItemId, "C", 480)).Value;
        var d = (await kit.AddTaskAsync(ofAnotherAccount.ItemId, "D", 480)).Value;

        // Act
        var charges = await kit.RunAsync(async services =>
        {
            var resolver = new ProjectTaskTimeChargeResolver(services.GetRequiredService<ProjectTaskStore>(), services.GetRequiredService<ProjectStore>(), coverage.Object, agreements.Object);

            return new[]
            {
                await resolver.ResolveAsync(Entry(a.ItemId), TestContext.Current.CancellationToken),
                await resolver.ResolveAsync(Entry(b.ItemId), TestContext.Current.CancellationToken),
                await resolver.ResolveAsync(Entry(c.ItemId), TestContext.Current.CancellationToken),
                await resolver.ResolveAsync(new TimeEntry { Source = "Ticket", SourceRef = "Ticket:t-1", StartUtc = CalendarTestHarnessNow }, TestContext.Current.CancellationToken),
                await resolver.ResolveAsync(Entry(d.ItemId), TestContext.Current.CancellationToken),
                await resolver.ResolveAsync(OnProject(ofAnotherAccount), TestContext.Current.CancellationToken),
                await resolver.ResolveAsync(OnProject(ofAnotherAccountNotCovered), TestContext.Current.CancellationToken),
                await resolver.ResolveAsync(OnProject(withoutAccount), TestContext.Current.CancellationToken),
                await resolver.ResolveAsync(OnProject(withRemovedAgreement), TestContext.Current.CancellationToken),
            };
        });

        // Assert: the project's own agreement first, then the covering agreement of its account, then nothing.
        Assert.Equal(new RecordRef(AgreementsConstants.RecordKind, "agr-fixed"), charges[0]);
        Assert.Equal(new RecordRef(AgreementsConstants.RecordKind, "agr-umbrella"), charges[1]);
        Assert.True(charges[2].IsEmpty);
        Assert.True(charges[3].IsEmpty);

        // An agreement of another account, saved before projects were checked, is passed over, on a task and on the project.
        Assert.Equal(new RecordRef(AgreementsConstants.RecordKind, "agr-umbrella"), charges[4]);
        Assert.Equal(new RecordRef(AgreementsConstants.RecordKind, "agr-umbrella"), charges[5]);
        Assert.True(charges[6].IsEmpty);
        Assert.Equal(new RecordRef(AgreementsConstants.RecordKind, "agr-other"), charges[7]);
        Assert.Equal(new RecordRef(AgreementsConstants.RecordKind, "agr-gone"), charges[8]);

        static TimeEntry OnProject(Project project)
            => new() { UserId = "tech", Source = ProjectsConstants.TimeSource, SourceRef = ProjectTime.SourceRefOfProject(project.ItemId), StartUtc = CalendarTestHarnessNow };
    }

    [Theory]
    [InlineData(ProjectBillingMethod.TimeAndMaterials, "acc-acme", true)]
    [InlineData(ProjectBillingMethod.Retainer, "acc-acme", true)]
    [InlineData(ProjectBillingMethod.FixedPrice, "acc-acme", false)]
    [InlineData(ProjectBillingMethod.NonBillable, "acc-acme", false)]
    [InlineData(ProjectBillingMethod.TimeAndMaterials, null, false)]
    public async Task ProjectTaskTime_BilledAsTheProjectIs_ToItsAccount(ProjectBillingMethod method, string accountId, bool billable)
    {
        // Arrange
        await using var kit = await ProjectsKit.CreateAsync();
        var project = await kit.AddProjectAsync(project => (project.AccountId, project.BillingMethod) = (accountId, method));
        var task = (await kit.AddTaskAsync(project.ItemId, "Install", 480)).Value;
        var ticket = new TimeEntry { Source = "Ticket", SourceRef = "Ticket:t-1", StartUtc = CalendarTestHarnessNow };

        // Act
        var onProject = new TimeEntry { Source = ProjectsConstants.TimeSource, SourceRef = ProjectTime.SourceRefOfProject(project.ItemId), StartUtc = CalendarTestHarnessNow };
        var (bills, billsTicket, party, ticketParty, projectBills, projectParty) = await kit.RunAsync(async services =>
        {
            var rule = ActivatorUtilities.CreateInstance<ProjectTimeBillingRule>(services);
            var parties = ActivatorUtilities.CreateInstance<ProjectTimeEntryPartyResolver>(services);

            return (
                await rule.IsBillableAsync(Entry(task.ItemId), TestContext.Current.CancellationToken),
                await rule.IsBillableAsync(ticket, TestContext.Current.CancellationToken),
                await parties.ResolveAsync(Entry(task.ItemId), TestContext.Current.CancellationToken),
                await parties.ResolveAsync(ticket, TestContext.Current.CancellationToken),
                await rule.IsBillableAsync(onProject, TestContext.Current.CancellationToken),
                await parties.ResolveAsync(onProject, TestContext.Current.CancellationToken));
        });

        // Assert: time on the project as a whole is billed like time on its tasks, and other modules' time is left to them.
        Assert.Equal((bills, party), (projectBills, projectParty));
        Assert.Equal(billable, bills);
        Assert.Equal(accountId is null ? default : new RecordRef("Account", accountId), party);
        Assert.True(billsTicket);
        Assert.True(ticketParty.IsEmpty);
    }

    private static readonly DateTime CalendarTestHarnessNow = new(2026, 11, 16, 17, 0, 0, DateTimeKind.Utc);

    private static TimeEntry Entry(string taskId)
        => new()
        {
            UserId = "tech",
            Source = ProjectsConstants.TimeSource,
            SourceRef = ProjectTime.SourceRefOf(taskId),
            StartUtc = CalendarTestHarnessNow,
        };

    private static ProjectTaskBoardSource Source(IServiceProvider services, IProjectTaskService tasks)
        => new(
            services.GetRequiredService<IProjectAccessService>(),
            tasks,
            services.GetRequiredService<ProjectTaskStore>(),
            services.GetRequiredService<ProjectStore>(),
            RecipeRoundTrip.Localizer<ProjectTaskBoardSource>());
}
