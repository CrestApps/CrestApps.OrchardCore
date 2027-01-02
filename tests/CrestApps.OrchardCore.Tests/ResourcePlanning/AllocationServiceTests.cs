using System.Security.Claims;
using CrestApps.OrchardCore.Dispatch;
using CrestApps.OrchardCore.Dispatch.Models;
using CrestApps.OrchardCore.Dispatch.ResourcePlanning;
using CrestApps.OrchardCore.Projects;
using CrestApps.OrchardCore.Projects.Models;
using CrestApps.OrchardCore.Projects.ResourcePlanning;
using CrestApps.OrchardCore.Records;
using CrestApps.OrchardCore.ResourcePlanning;
using CrestApps.OrchardCore.ResourcePlanning.Models;
using CrestApps.OrchardCore.ResourcePlanning.Services;
using CrestApps.OrchardCore.Staff.Services;
using CrestApps.OrchardCore.Tickets;
using CrestApps.OrchardCore.Tickets.Models;
using CrestApps.OrchardCore.Tickets.ResourcePlanning;
using CrestApps.OrchardCore.Workforce.Models;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.Localization;
using Moq;
using OrchardCore.ContentManagement;

namespace CrestApps.OrchardCore.Tests.ResourcePlanning;

/// <summary>
/// Allocations (WP10-T03): soft and hard bookings of a person's hours, the over-capacity rule for hard ones, moves and
/// releases under the person's lock, release when the work is cancelled or done, and the look again at a person's
/// confirmed hours when their time off is approved.
/// </summary>
public sealed class AllocationServiceTests
{
    // Monday 7 December 2026: Ana works 8 hours a day, Monday to Friday, in New York.
    private static readonly DateOnly _monday = new(2026, 12, 7);

    private static readonly RecordRef _task = new(ProjectsConstants.RecordKinds.ProjectTask, "task-1");

    [Fact]
    public async Task HardOverCapacity_RefusedWithoutPermission()
    {
        // Arrange: six confirmed hours already on Monday.
        await using var kit = await CreateKitAsync();
        await BookAsync(kit, Planner(), Hard(_monday, _monday, 360));

        // Act
        var refused = await BookAsync(kit, Planner(), Hard(_monday, _monday, 240));
        var noReason = await BookAsync(kit, Planner(ResourcePlanningPermissions.OverrideOverallocation), Hard(_monday, _monday, 240));
        var overridden = await BookAsync(kit, Planner(ResourcePlanningPermissions.OverrideOverallocation), Hard(_monday, _monday, 240, reason: "Go-live weekend cover."));

        // Assert
        Assert.False(refused.Succeeded);
        Assert.True(refused.RequiresOverride);
        Assert.Equal([_monday], refused.OverallocatedDates);
        Assert.False(noReason.Succeeded);
        Assert.True(noReason.RequiresOverride);
        Assert.True(overridden.Succeeded, string.Join(" ", overridden.Errors));
        Assert.Equal("planner", overridden.Allocation.OverriddenBy);
        Assert.Contains("over:ana:12-07", kit.Observer.Events);
    }

    [Fact]
    public async Task SoftOverCapacity_Booked()
    {
        // Arrange
        await using var kit = await CreateKitAsync();
        await BookAsync(kit, Planner(), Hard(_monday, _monday, 480));

        // Act: tentative hours never need an override.
        var soft = await BookAsync(kit, Planner(), Hard(_monday, _monday, 240) with { Kind = AllocationKind.Soft });

        // Assert
        Assert.True(soft.Succeeded, string.Join(" ", soft.Errors));
        Assert.Empty(soft.OverallocatedDates);
    }

    [Fact]
    public async Task OutOfScope_Refused()
    {
        // Arrange: a manager who may book allocations but manages only Bob.
        await using var kit = await CreateKitAsync();
        kit.AddPerson("bob");
        kit.StaffScopes["manager"] = new StaffScope(false, new HashSet<string>(), new HashSet<string> { "bob" });
        var manager = ResourcePlanningKit.User("manager", ResourcePlanningPermissions.ViewResourcePlans, ResourcePlanningPermissions.ManageAllocations);

        // Act
        var ana = await BookAsync(kit, manager, Hard(_monday, _monday, 60));
        var bob = await BookAsync(kit, manager, Hard(_monday, _monday, 60) with { StaffMemberId = "bob" });

        // Assert
        Assert.False(ana.Succeeded);
        Assert.True(bob.Succeeded, string.Join(" ", bob.Errors));
    }

    [Fact]
    public async Task SameIdempotencyKey_BooksOnce()
    {
        // Arrange
        await using var kit = await CreateKitAsync();
        var request = Hard(_monday, _monday.AddDays(4), 120) with { IdempotencyKey = "ProjectTask:task-1:ana" };

        // Act
        var first = await BookAsync(kit, Planner(), request);
        var second = await BookAsync(kit, Planner(), request);

        // Assert
        Assert.Equal(first.Allocation.ItemId, second.Allocation.ItemId);
        Assert.Single(kit.Observer.Events, text => text.StartsWith("booked:", StringComparison.Ordinal));
    }

    [Fact]
    public async Task MoveAndConfirm_CheckTheNewDates()
    {
        // Arrange: Tuesday is full; a tentative booking on Monday.
        await using var kit = await CreateKitAsync();
        await BookAsync(kit, Planner(), Hard(_monday.AddDays(1), _monday.AddDays(1), 480));
        var soft = await BookAsync(kit, Planner(), Hard(_monday, _monday, 240) with { Kind = AllocationKind.Soft });

        // Act: confirming it on Monday fits; moving the confirmed hours to Tuesday doesn't.
        var confirmed = await ChangeAsync(kit, soft.Allocation.ItemId, Hard(_monday, _monday, 240));
        var moved = await ChangeAsync(kit, soft.Allocation.ItemId, Hard(_monday.AddDays(1), _monday.AddDays(1), 240));

        // Assert
        Assert.True(confirmed.Succeeded, string.Join(" ", confirmed.Errors));
        Assert.Equal(AllocationKind.Hard, confirmed.Allocation.Kind);
        Assert.Contains("changed:Soft->Hard", kit.Observer.Events);
        Assert.False(moved.Succeeded);
        Assert.True(moved.RequiresOverride);
    }

    [Fact]
    public async Task Cancelled_Releases()
    {
        // Arrange: two allocations of a task, and one of other work.
        await using var kit = await CreateKitAsync();
        kit.AddPerson("bob");
        await BookAsync(kit, Planner(), Hard(_monday, _monday, 120));
        await BookAsync(kit, Planner(), Hard(_monday, _monday, 120) with { StaffMemberId = "bob" });
        var other = await BookAsync(kit, Planner(), Hard(_monday, _monday, 120) with { WorkItem = new RecordRef(ProjectsConstants.RecordKinds.ProjectTask, "task-2") });

        // Act
        var released = await kit.RunAsync(services => services.GetRequiredService<IAllocationService>().ReleaseForWorkItemAsync(_task, "The task was cancelled.", TestContext.Current.CancellationToken));
        var stillActive = await kit.RunAsync(services => services.GetRequiredService<IAllocationService>().FindAsync(other.Allocation.ItemId, TestContext.Current.CancellationToken));

        // Assert
        Assert.Equal(2, released);
        Assert.Equal(AllocationStatus.Active, stillActive.Status);
        Assert.Equal(2, kit.Observer.Events.Count(text => text == "released:The task was cancelled."));
    }

    [Fact]
    public async Task Released_CountsNoMore()
    {
        // Arrange: Monday full of confirmed hours, then released.
        await using var kit = await CreateKitAsync();
        var full = await BookAsync(kit, Planner(), Hard(_monday, _monday, 480));
        await kit.RunAsync(services => services.GetRequiredService<IAllocationService>().ReleaseAsync(full.Allocation.ItemId, "Not needed.", Planner(), TestContext.Current.CancellationToken));

        // Act
        var again = await BookAsync(kit, Planner(), Hard(_monday, _monday, 480));

        // Assert
        Assert.True(again.Succeeded, string.Join(" ", again.Errors));
    }

    [Fact]
    public async Task TimeOffApproval_ReevaluatesConfirmedHours()
    {
        // Arrange: four confirmed hours a day all week, then Wednesday off.
        await using var kit = await CreateKitAsync();
        var week = await BookAsync(kit, Planner(), Hard(_monday, _monday.AddDays(4), 240));
        var request = new TimeOffRequest { WorkerId = "ana", StartDate = _monday.AddDays(2), EndDate = _monday.AddDays(2), Status = TimeOffRequestStatus.Approved };
        kit.TimeOff.Add(request);

        // Act
        await kit.RunAsync(services => ActivatorUtilities.CreateInstance<global::CrestApps.OrchardCore.ResourcePlanning.Services.TimeOffAllocationObserver>(services).ChangedAsync(request, TestContext.Current.CancellationToken));
        var allocation = await kit.RunAsync(services => services.GetRequiredService<IAllocationService>().FindAsync(week.Allocation.ItemId, TestContext.Current.CancellationToken));

        // Assert
        Assert.True(allocation.Conflict);
        Assert.Contains("over:ana:12-09", kit.Observer.Events);
    }

    [Fact]
    public async Task RoleDemand_Filled_TheWorkFollows()
    {
        // Arrange: a role demand of a source that records the assignment.
        var source = new AssigningSource();
        await using var kit = await CreateKitAsync(services => services.AddWorkItemSource<AssigningSource>(ProjectsConstants.RecordKinds.ProjectTask).AddSingleton(source));

        // Act
        var booked = await BookAsync(kit, Planner(), Hard(_monday, _monday, 120) with { WorkRoleId = "engineer", AssignWorkItem = true });

        // Assert
        Assert.True(booked.Succeeded, string.Join(" ", booked.Errors));
        Assert.Equal(("task-1", "ana", "u-ana"), source.Assigned);
    }

    [Fact]
    public async Task ProjectTaskCancelled_ReleasesItsAllocations()
    {
        // Arrange
        var allocations = new Mock<IAllocationService>();
        var releaser = new ProjectAllocationReleaser(
            new Lazy<IAllocationService>(Services(allocations.Object).GetRequiredService<IAllocationService>),
            Mock.Of<global::YesSql.ISession>(),
            Localizer<ProjectAllocationReleaser>());
        var task = new ProjectTask { ItemId = "task-1", Status = ProjectTaskStatus.Cancelled };

        // Act
        await releaser.OnTaskStatusChangedAsync(new Project(), task, ProjectTaskStatus.InProgress, TestContext.Current.CancellationToken);

        // Assert
        allocations.Verify(service => service.ReleaseForWorkItemAsync(_task, It.IsAny<string>(), It.IsAny<CancellationToken>()), Times.Once);
    }

    [Fact]
    public async Task TicketClosedOrMerged_ReleasesItsAllocations()
    {
        // Arrange
        var allocations = new Mock<IAllocationService>();
        var releaser = new TicketAllocationReleaser(new Lazy<IAllocationService>(Services(allocations.Object).GetRequiredService<IAllocationService>), Localizer<TicketAllocationReleaser>());
        var ticket = new ContentItem { ContentItemId = "t-1" };

        // Act
        await releaser.StatusChangedAsync(ticket, new TicketStatus { Category = TicketStatusCategory.Open }, new TicketStatus { Category = TicketStatusCategory.Pending }, TestContext.Current.CancellationToken);
        await releaser.StatusChangedAsync(ticket, new TicketStatus { Category = TicketStatusCategory.Open }, new TicketStatus { Category = TicketStatusCategory.Closed }, TestContext.Current.CancellationToken);
        await releaser.MergedAsync(ticket, new ContentItem { ContentItemId = "t-2" }, TestContext.Current.CancellationToken);

        // Assert: not for pending, once each for closed and merged.
        allocations.Verify(service => service.ReleaseForWorkItemAsync(new RecordRef(TicketsConstants.RecordKind, "t-1"), It.IsAny<string>(), It.IsAny<CancellationToken>()), Times.Exactly(2));
    }

    [Fact]
    public async Task VisitCanceled_ReleasesItsAllocations()
    {
        // Arrange
        var allocations = new Mock<IAllocationService>();
        var releaser = new VisitAllocationReleaser(new Lazy<IAllocationService>(Services(allocations.Object).GetRequiredService<IAllocationService>), Localizer<VisitAllocationReleaser>());

        // Act
        await releaser.OnEventAsync(new ServiceVisit { ItemId = "v-1", Status = VisitStatus.Scheduled }, DispatchConstants.Events.StatusChanged, null, TestContext.Current.CancellationToken);
        await releaser.OnEventAsync(new ServiceVisit { ItemId = "v-1", Status = VisitStatus.Canceled }, DispatchConstants.Events.StatusChanged, null, TestContext.Current.CancellationToken);

        // Assert
        allocations.Verify(service => service.ReleaseForWorkItemAsync(new RecordRef(ServiceVisitWorkItemSource.WorkItemKind, "v-1"), It.IsAny<string>(), It.IsAny<CancellationToken>()), Times.Once);
    }

    private static async Task<ResourcePlanningKit> CreateKitAsync(Action<IServiceCollection> configure = null)
    {
        var kit = await ResourcePlanningKit.CreateAsync(configure);

        kit.Holidays.DateExceptions.Clear();
        kit.AddPerson("ana", member => member.ContractedHoursPerWeek = 40);

        return kit;
    }

    private static ClaimsPrincipal Planner(params global::OrchardCore.Security.Permissions.Permission[] extra)
        => ResourcePlanningKit.User("planner", [ResourcePlanningPermissions.ViewAllResourcePlans, ResourcePlanningPermissions.ManageAllocations, .. extra]);

    private static AllocationRequest Hard(DateOnly start, DateOnly end, int minutesPerDay, string reason = null)
        => new()
        {
            WorkItem = _task,
            StaffMemberId = "ana",
            StartDate = start,
            EndDate = end,
            MinutesPerDay = minutesPerDay,
            Kind = AllocationKind.Hard,
            OverrideReason = reason,
        };

    private static Task<AllocationResult> BookAsync(ResourcePlanningKit kit, ClaimsPrincipal actor, AllocationRequest request)
        => kit.RunAsync(services => services.GetRequiredService<IAllocationService>().BookAsync(request, actor, TestContext.Current.CancellationToken));

    private static Task<AllocationResult> ChangeAsync(ResourcePlanningKit kit, string id, AllocationRequest request)
        => kit.RunAsync(services => services.GetRequiredService<IAllocationService>().ChangeAsync(id, request, Planner(), TestContext.Current.CancellationToken));

    // The releasers resolve the allocation service when they use it.
    private static ServiceProvider Services(IAllocationService allocations)
        => new ServiceCollection().AddSingleton(allocations).BuildServiceProvider();

    private static IStringLocalizer<T> Localizer<T>()
        => global::CrestApps.OrchardCore.Tests.Doubles.RecipeRoundTrip.Localizer<T>();

    private sealed class AssigningSource : IWorkItemSource
    {
        public (string Id, string StaffMemberId, string UserId) Assigned { get; private set; }

        public string Kind => ProjectsConstants.RecordKinds.ProjectTask;

        public LocalizedString DisplayName => new("Tasks", "Tasks");

        public Task<IReadOnlyList<WorkItemSummary>> ListAsync(WorkItemQuery query, ClaimsPrincipal viewer, CancellationToken cancellationToken = default)
            => Task.FromResult<IReadOnlyList<WorkItemSummary>>([]);

        public Task<IReadOnlyList<WorkItemSummary>> GetAsync(IReadOnlyCollection<string> ids, ClaimsPrincipal viewer, CancellationToken cancellationToken = default)
            => Task.FromResult<IReadOnlyList<WorkItemSummary>>([]);

        public Task<IReadOnlyList<WorkItemSummary>> SearchAsync(string text, ClaimsPrincipal viewer, int take, CancellationToken cancellationToken = default)
            => Task.FromResult<IReadOnlyList<WorkItemSummary>>([]);

        public Task<WorkItemAssignResult> AssignAsync(string id, WorkItemPerson person, ClaimsPrincipal actor, CancellationToken cancellationToken = default)
        {
            Assigned = (id, person.StaffMemberId, person.UserId);

            return Task.FromResult(new WorkItemAssignResult());
        }
    }
}
