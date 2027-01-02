using System.Security.Claims;
using CrestApps.OrchardCore.Dispatch;
using CrestApps.OrchardCore.Dispatch.Core.Indexes;
using CrestApps.OrchardCore.Dispatch.Core.Services;
using CrestApps.OrchardCore.Dispatch.Models;
using CrestApps.OrchardCore.Dispatch.ResourcePlanning;
using CrestApps.OrchardCore.Projects;
using CrestApps.OrchardCore.Projects.ResourcePlanning;
using CrestApps.OrchardCore.Projects.Services;
using CrestApps.OrchardCore.Records;
using CrestApps.OrchardCore.ResourcePlanning;
using CrestApps.OrchardCore.ResourcePlanning.Core.Services;
using CrestApps.OrchardCore.ResourcePlanning.Models;
using CrestApps.OrchardCore.ResourcePlanning.Services;
using CrestApps.OrchardCore.Staff.Models;
using CrestApps.OrchardCore.Staff.Services;
using CrestApps.OrchardCore.Tests.Calendars;
using CrestApps.OrchardCore.Tests.Projects;
using CrestApps.OrchardCore.Tickets;
using CrestApps.OrchardCore.Tickets.Core.Indexes;
using CrestApps.OrchardCore.Tickets.Models;
using CrestApps.OrchardCore.Tickets.ResourcePlanning;
using CrestApps.OrchardCore.Tickets.Services;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.Localization;
using Microsoft.Extensions.Options;
using Moq;
using OrchardCore.ContentManagement;
using YesSql;

namespace CrestApps.OrchardCore.Tests.ResourcePlanning;

/// <summary>
/// The work item sources (WP10-T01): project tasks and role demands, tickets with planned dates and field visits, each
/// read for the people asked for in a period, masked where the viewer may not see them, and the directory that reads
/// them all.
/// </summary>
public sealed class WorkItemSourceTests
{
    // The week of Monday 7 December 2026, in UTC.
    private static readonly DateTime _weekStart = new(2026, 12, 7, 5, 0, 0, DateTimeKind.Utc);
    private static readonly DateTime _weekEnd = new(2026, 12, 14, 5, 0, 0, DateTimeKind.Utc);

    [Fact]
    public async Task ProjectTasks_AssignedWorkAndRoleDemands_InThePeriod()
    {
        // Arrange
        await using var kit = await ProjectsKit.CreateAsync();
        var project = await kit.AddProjectAsync(project => (project.ManagerUserId, project.Name) = ("pm", "Migration"));
        await kit.AddTaskAsync(project.ItemId, "Design", 960, task => task.AssigneeUserId = "ana");
        await kit.AddTaskAsync(project.ItemId, "Build", 1440, task => task.WorkRoleId = "engineer");
        await kit.AddTaskAsync(project.ItemId, "Review", 480, task => task.WorkRoleId = "analyst");
        await kit.AddTaskAsync(project.ItemId, "Kickoff", 0, task => task.AssigneeUserId = "ana");
        await kit.AddTaskAsync(project.ItemId, "Someone else's", 480, task => task.AssigneeUserId = "bob");
        var query = new WorkItemQuery
        {
            FromUtc = _weekStart,
            ToUtc = _weekEnd,
            People = [new WorkItemPerson("staff-ana", "ana")],
            IncludeRoleDemands = true,
            WorkRoleIds = ["engineer"],
        };

        // Act
        var items = await kit.RunAsync(services => ProjectSource(services).ListAsync(query, ProjectsKit.User("pm", ProjectsPermissions.ViewOwnProjects), TestContext.Current.CancellationToken));

        // Assert: Ana's task with her staff member and its effort, and the engineer demand; not the milestone, not the
        // analyst demand, not Bob's task.
        Assert.Equal(["Design", "Build"], items.Select(item => item.Title));
        var design = items[0];
        Assert.Equal("staff-ana", Assert.Single(design.Assignees).StaffMemberId);
        Assert.Equal(960, design.EffortMinutes);
        Assert.Equal(new RecordRef(ProjectsConstants.RecordKinds.Project, project.ItemId), design.Parent);
        Assert.True(design.CanView);
        Assert.True(items[1].IsRoleDemand);
        Assert.Equal("engineer", items[1].WorkRoleId);
    }

    [Fact]
    public async Task ProjectTasks_ProjectTheViewerCantSee_MaskedAsBusy()
    {
        // Arrange
        await using var kit = await ProjectsKit.CreateAsync();
        var project = await kit.AddProjectAsync(project => project.ManagerUserId = "someone");
        await kit.AddTaskAsync(project.ItemId, "Secret design", 480, task => task.AssigneeUserId = "ana");
        var query = new WorkItemQuery { FromUtc = _weekStart, ToUtc = _weekEnd, People = [new WorkItemPerson("staff-ana", "ana")] };

        // Act
        var items = await kit.RunAsync(services => ProjectSource(services).ListAsync(query, ProjectsKit.User("pm", ProjectsPermissions.ViewOwnProjects), TestContext.Current.CancellationToken));

        // Assert
        var item = Assert.Single(items);
        Assert.False(item.CanView);
        Assert.Null(item.Title);
        Assert.Null(item.Number);
        Assert.Null(item.Url);
        Assert.True(item.Parent.IsEmpty);
        Assert.Equal(480, item.EffortMinutes);
    }

    [Fact]
    public async Task ProjectTasks_FillingARoleDemand_AssignsTheTask()
    {
        // Arrange
        await using var kit = await ProjectsKit.CreateAsync();
        var project = await kit.AddProjectAsync(project => project.ManagerUserId = "pm");
        var build = (await kit.AddTaskAsync(project.ItemId, "Build", 1440, task => task.WorkRoleId = "engineer")).Value;

        // Act
        var result = await kit.RunAsync(services => ProjectSource(services).AssignAsync(build.ItemId, new WorkItemPerson("staff-ana", "ana"), ProjectsKit.User("pm", ProjectsPermissions.ViewOwnProjects), TestContext.Current.CancellationToken));
        var assignee = await kit.RunAsync(async services => (await services.GetRequiredService<IProjectTaskService>().FindAsync(build.ItemId, TestContext.Current.CancellationToken)).AssigneeUserId);

        // Assert
        Assert.True(result.Succeeded, string.Join(" ", result.Errors));
        Assert.Equal("ana", assignee);
    }

    [Fact]
    public async Task Tickets_PlannedTicketsOfThePeople_MaskedOutsideTheScope()
    {
        // Arrange
        await using var harness = await CalendarTestHarness.CreateAsync(null, TicketIndexSchema.CreateAsync, [new TicketIndexProvider()]);
        var monday = new DateTime(2026, 12, 7, 14, 0, 0, DateTimeKind.Utc);
        await harness.RunAsync(async services =>
        {
            var session = services.GetRequiredService<ISession>();

            await session.SaveAsync(Ticket("t1", "support", "ana", monday, 120));
            await session.SaveAsync(Ticket("t2", "hr", "ana", monday.AddDays(1), 60));
            await session.SaveAsync(Ticket("t3", "support", "ana", null, 60));
            await session.SaveAsync(Ticket("t4", "support", "ana", monday.AddDays(14), 60));
            await session.SaveAsync(Ticket("t5", "support", "bob", monday, 60));
            await session.SaveAsync(Ticket("t6", "support", "ana", monday, 60, TicketStatusCategory.Solved));
        });
        var access = new Mock<ITicketAccessService>();
        access.Setup(service => service.ApplyScopeAsync(It.IsAny<ClaimsPrincipal>(), It.IsAny<TicketQuery>(), It.IsAny<CancellationToken>()))
            .ReturnsAsync(new TicketScopedQuery { Query = new TicketQuery(), AllDeskIds = ["support"] });
        var query = new WorkItemQuery { FromUtc = _weekStart, ToUtc = _weekEnd, People = [new WorkItemPerson("staff-ana", "ana")] };

        // Act
        var items = await harness.RunAsync(services => new TicketWorkItemSource(
            services.GetRequiredService<ISession>(),
            Mock.Of<IContentManager>(),
            access.Object,
            new Lazy<ITicketService>(services.GetRequiredService<ITicketService>),
            services.GetRequiredService<IStringLocalizer<TicketWorkItemSource>>()).ListAsync(query, CalendarTestHarness.User("lead"), TestContext.Current.CancellationToken), commit: false);

        // Assert: t1 on a desk the viewer sees, t2 masked; no unplanned, later, other person's or solved ticket.
        Assert.Equal(2, items.Count);
        Assert.Equal("Ticket t1", items[0].Title);
        Assert.Equal(120, items[0].EffortMinutes);
        Assert.Equal(monday.AddMinutes(120), items[0].EndUtc);
        Assert.Equal("staff-ana", Assert.Single(items[0].Assignees).StaffMemberId);
        Assert.False(items[1].CanView);
        Assert.Null(items[1].Title);
        Assert.Equal(60, items[1].EffortMinutes);
    }

    [Fact]
    public async Task Visits_ScheduledVisitsOfTheWorkers_VisibleWithViewDispatch()
    {
        // Arrange
        await using var harness = await CalendarTestHarness.CreateAsync(null, DispatchIndexSchema.CreateAsync, [new ServiceVisitIndexProvider()], [DispatchConstants.CollectionName]);
        var monday = new DateTime(2026, 12, 7, 14, 0, 0, DateTimeKind.Utc);
        await harness.RunAsync(async services =>
        {
            var session = services.GetRequiredService<ISession>();

            await session.SaveAsync(Visit("v1", "staff-ana", monday, 90, VisitStatus.Scheduled, travel: 30), collection: DispatchConstants.CollectionName);
            await session.SaveAsync(Visit("v2", "staff-ana", monday.AddDays(1), 60, VisitStatus.Canceled), collection: DispatchConstants.CollectionName);
            await session.SaveAsync(Visit("v3", "staff-bob", monday, 60, VisitStatus.Scheduled), collection: DispatchConstants.CollectionName);
        });
        var query = new WorkItemQuery { FromUtc = _weekStart, ToUtc = _weekEnd, People = [new WorkItemPerson("staff-ana", null)] };

        // Act
        var seen = await harness.RunAsync(services => VisitSource(services).ListAsync(query, CalendarTestHarness.User("dispatcher", DispatchPermissions.ViewDispatch.Name), TestContext.Current.CancellationToken), commit: false);
        var masked = await harness.RunAsync(services => VisitSource(services).ListAsync(query, CalendarTestHarness.User("someone"), TestContext.Current.CancellationToken), commit: false);

        // Assert
        var visit = Assert.Single(seen);
        Assert.Equal("WO-1 Fix the boiler", visit.Title);
        Assert.Equal(120, visit.EffortMinutes);
        Assert.Equal("staff-ana", Assert.Single(visit.Assignees).StaffMemberId);
        Assert.False(Assert.Single(masked).CanView);
        Assert.Null(masked[0].Title);
    }

    [Fact]
    public async Task Directory_ReadsEverySource_FillsStaffMembers_AndMasksAgain()
    {
        // Arrange
        var leaky = new WorkItemSummary
        {
            Item = new RecordRef("Fake", "1"),
            Title = "Leaked title",
            Number = "F-1",
            CanView = false,
            Assignees = [new WorkItemPerson(null, "ana")],
            StartUtc = _weekStart,
            EndUtc = _weekEnd,
        };
        var staff = new Mock<IStaffMemberManager>();
        staff.Setup(manager => manager.GetByUserIdsAsync(It.IsAny<IEnumerable<string>>(), It.IsAny<CancellationToken>()))
            .ReturnsAsync([new StaffMember { ItemId = "staff-ana", UserId = "ana" }]);
        var sources = new Lazy<IEnumerable<IWorkItemSource>>(() => [new FakeSource(leaky)]);
        var options = new ResourcePlanningOptions();
        options.WorkItemSources["Fake"] = typeof(FakeSource);
        var directory = new DefaultWorkItemDirectory(sources, staff.Object, Options.Create(options));

        // Act
        var items = await directory.ListAsync(new WorkItemQuery { FromUtc = _weekStart, ToUtc = _weekEnd }, null, TestContext.Current.CancellationToken);
        var none = await new DefaultWorkItemDirectory(sources, staff.Object, Options.Create(new ResourcePlanningOptions())).ListAsync(new WorkItemQuery(), null, TestContext.Current.CancellationToken);

        // Assert
        var item = Assert.Single(items);
        Assert.Null(item.Title);
        Assert.Null(item.Number);
        Assert.Equal("staff-ana", Assert.Single(item.Assignees).StaffMemberId);
        Assert.Empty(none);
    }

    private static ProjectTaskWorkItemSource ProjectSource(IServiceProvider services)
        => ActivatorUtilities.CreateInstance<ProjectTaskWorkItemSource>(services);

    private static ServiceVisitWorkItemSource VisitSource(IServiceProvider services)
        => ActivatorUtilities.CreateInstance<ServiceVisitWorkItemSource>(services, new ServiceVisitStore(services.GetRequiredService<ISession>()));

    private static ContentItem Ticket(string id, string deskId, string assigneeId, DateTime? start, int minutes, TicketStatusCategory category = TicketStatusCategory.Open)
    {
        var item = new ContentItem
        {
            ContentItemId = id,
            ContentType = TicketsConstants.DefaultContentType,
            Latest = true,
            Published = true,
            DisplayText = "Ticket " + id,
            CreatedUtc = CalendarTestHarness.Now,
            ModifiedUtc = CalendarTestHarness.Now,
        };

        item.Apply(new TicketPart
        {
            Number = id,
            DeskId = deskId,
            AssigneeId = assigneeId,
            StatusCategory = category,
            EstimatedStartUtc = start,
            EstimatedMinutes = minutes,
        });

        return item;
    }

    private static ServiceVisit Visit(string id, string workerId, DateTime start, int minutes, VisitStatus status, int? travel = null)
        => new()
        {
            ItemId = id,
            Number = "V-" + id,
            WorkOrderNumber = "WO-1",
            Summary = "Fix the boiler",
            Status = status,
            DurationMinutes = minutes,
            TravelMinutes = travel,
            StartUtc = start,
            EndUtc = start.AddMinutes(minutes),
            LeadWorkerId = workerId,
            WorkerIds = [workerId],
            CreatedUtc = CalendarTestHarness.Now,
        };

    private sealed class FakeSource : IWorkItemSource
    {
        private readonly WorkItemSummary _item;

        public FakeSource(WorkItemSummary item)
        {
            _item = item;
        }

        public string Kind => "Fake";

        public LocalizedString DisplayName => new("Fake", "Fake");

        public Task<IReadOnlyList<WorkItemSummary>> ListAsync(WorkItemQuery query, ClaimsPrincipal viewer, CancellationToken cancellationToken = default)
            => Task.FromResult<IReadOnlyList<WorkItemSummary>>([_item]);

        public Task<IReadOnlyList<WorkItemSummary>> GetAsync(IReadOnlyCollection<string> ids, ClaimsPrincipal viewer, CancellationToken cancellationToken = default)
            => Task.FromResult<IReadOnlyList<WorkItemSummary>>([_item]);

        public Task<IReadOnlyList<WorkItemSummary>> SearchAsync(string text, ClaimsPrincipal viewer, int take, CancellationToken cancellationToken = default)
            => Task.FromResult<IReadOnlyList<WorkItemSummary>>([]);
    }
}
