using System.Diagnostics;
using System.Security.Claims;
using CrestApps.OrchardCore.Calendars;
using CrestApps.OrchardCore.Records;
using CrestApps.OrchardCore.ResourcePlanning;
using CrestApps.OrchardCore.ResourcePlanning.Models;
using CrestApps.OrchardCore.ResourcePlanning.Services;
using CrestApps.OrchardCore.Skills.Services;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.Localization;
using Moq;

namespace CrestApps.OrchardCore.Tests.ResourcePlanning;

/// <summary>
/// The planning board (WP10-T04): people by time with capacity and demand in each column, work the viewer may not see
/// shown as busy through each source's own access rule, role demand rows, and the board for 200 people over 12 weeks
/// within the 1.5-second budget (decision D-26).
/// </summary>
public sealed class ResourcePlanningBoardTests
{
    private static readonly DateOnly _monday = new(2026, 12, 7);

    [Fact]
    public async Task Board_MasksTitles()
    {
        // Arrange: Ana has a task the viewer may see and one they may not; two role demands, one of each.
        await using var kit = await CreateKitAsync();
        kit.AddPerson("ana", member => member.ContractedHoursPerWeek = 40);

        // Act
        var board = await BuildAsync(kit, new BoardQuery { Start = _monday, Weeks = 1, Granularity = BoardGranularity.Day });

        // Assert: the hidden task still takes Ana's time, as busy; its title and address never reach the board.
        var ana = Assert.Single(board.People);
        var tuesday = ana.Cells[1];
        Assert.Equal(480, tuesday.DemandMinutes);
        Assert.Contains(tuesday.Items, item => item.Title == "T-1 Visible task" && item.Url == "~/fake/visible");
        var masked = Assert.Single(tuesday.Items, item => item.Masked);
        Assert.Null(masked.Url);
        Assert.DoesNotContain(board.People.SelectMany(row => row.Cells).SelectMany(cell => cell.Items), item => item.Title == "Secret task");
        var role = Assert.Single(board.Roles);
        Assert.Equal("engineer", role.WorkRoleId);
        Assert.Equal(2, role.Demands.Count);
        Assert.Contains(role.Demands, demand => demand.Title == "T-3 Visible demand");
        Assert.Contains(role.Demands, demand => demand.Title is null && demand.Url is null);
    }

    [Fact]
    public async Task Board_ColumnsAndLevels()
    {
        // Arrange: Ana's work fills Tuesday and goes over it (a visible and a hidden 4-hour task, and a confirmed booking).
        await using var kit = await CreateKitAsync();
        kit.AddPerson("ana", member => member.ContractedHoursPerWeek = 40);
        await kit.RunAsync(services => services.GetRequiredService<IAllocationService>().BookAsync(new AllocationRequest
        {
            StaffMemberId = "ana",
            StartDate = _monday.AddDays(1),
            EndDate = _monday.AddDays(1),
            MinutesPerDay = 60,
            Kind = AllocationKind.Soft,
        }, Viewer(), TestContext.Current.CancellationToken));

        // Act
        var byDay = await BuildAsync(kit, new BoardQuery { Start = _monday, Weeks = 1, Granularity = BoardGranularity.Day });
        var byWeek = await BuildAsync(kit, new BoardQuery { Start = _monday, Weeks = 2, Granularity = BoardGranularity.Week });

        // Assert
        Assert.Equal(7, byDay.Columns.Count);
        Assert.Equal(["free", "over", "free", "free", "free", "off", "off"], byDay.People[0].Cells.Select(cell => cell.Level));
        Assert.Equal(2, byWeek.Columns.Count);
        Assert.Equal(2400, byWeek.People[0].Cells[0].CapacityMinutes);
        Assert.Equal(540, byWeek.People[0].Cells[0].DemandMinutes);
        Assert.True(byWeek.People[0].Cells[0].Overallocated);
    }

    [Fact]
    public async Task Board_200PeopleTwelveWeeks_WithinBudget()
    {
        // Arrange: 200 people on 40-hour contracts, each with two allocations and their scheduled work.
        await using var kit = await CreateKitAsync();

        for (var number = 0; number < 200; number++)
        {
            kit.AddPerson($"p{number:000}", member => member.ContractedHoursPerWeek = 40);
        }

        await kit.RunAsync(async services =>
        {
            var allocations = services.GetRequiredService<IAllocationService>();

            for (var number = 0; number < 200; number++)
            {
                await allocations.BookAsync(new AllocationRequest { StaffMemberId = $"p{number:000}", StartDate = _monday, EndDate = _monday.AddDays(27), MinutesPerDay = 120, Kind = AllocationKind.Soft }, Viewer(), TestContext.Current.CancellationToken);
                await allocations.BookAsync(new AllocationRequest { StaffMemberId = $"p{number:000}", StartDate = _monday.AddDays(28), EndDate = _monday.AddDays(83), TotalMinutes = 6000, Kind = AllocationKind.Soft }, Viewer(), TestContext.Current.CancellationToken);
            }
        });

        // Warm up once, as a running site is.
        await BuildAsync(kit, new BoardQuery { Start = _monday, Weeks = 1 });

        // Act
        var watch = Stopwatch.StartNew();
        var board = await BuildAsync(kit, new BoardQuery { Start = _monday, Weeks = 12, Granularity = BoardGranularity.Week });
        watch.Stop();

        // Assert
        Assert.Equal(200, board.People.Count);
        Assert.Equal(12, board.Columns.Count);
        Assert.True(watch.Elapsed < TimeSpan.FromSeconds(1.5), $"The board took {watch.Elapsed.TotalMilliseconds:0} ms.");
    }

    private static async Task<ResourcePlanningKit> CreateKitAsync()
    {
        var kit = await ResourcePlanningKit.CreateAsync(services =>
        {
            services.AddWorkItemSource<BoardSource>("Fake");
            services.AddScoped<ResourcePlanningLabels>();
            services.AddScoped<ResourcePlanningBoardService>();
            services.AddSingleton(Mock.Of<ISkillAssignmentService>());
        });

        kit.Holidays.DateExceptions.Clear();

        return kit;
    }

    private static Task<Board> BuildAsync(ResourcePlanningKit kit, BoardQuery query)
        => kit.RunAsync(services => services.GetRequiredService<ResourcePlanningBoardService>().BuildAsync(query, Viewer(), TestContext.Current.CancellationToken));

    private static ClaimsPrincipal Viewer()
        => ResourcePlanningKit.User("planner", ResourcePlanningPermissions.ViewAllResourcePlans, ResourcePlanningPermissions.ManageAllocations);

    /// <summary>
    /// Work of one kind for Ana: a task the viewer may see and one they may not (masked by the source, as a real source
    /// masks through its access rule), and two role demands.
    /// </summary>
    private sealed class BoardSource : IWorkItemSource
    {
        public string Kind => "Fake";

        public LocalizedString DisplayName => new("Fake", "Fake");

        public Task<IReadOnlyList<WorkItemSummary>> ListAsync(WorkItemQuery query, ClaimsPrincipal viewer, CancellationToken cancellationToken = default)
        {
            var tuesday = CalendarTime.ToUtc(new DateTime(2026, 12, 8, 9, 0, 0), ResourcePlanningKit.Zone);
            var items = new List<WorkItemSummary>();

            if (query.People.Any(person => person.StaffMemberId == "ana"))
            {
                items.Add(Item("1", "T-1", "Visible task", "~/fake/visible", tuesday, [new WorkItemPerson("ana", "u-ana")], null, canView: true));
                items.Add(Item("2", "T-2", "Secret task", "~/fake/secret", tuesday, [new WorkItemPerson("ana", "u-ana")], null, canView: false));
            }

            if (query.IncludeRoleDemands)
            {
                items.Add(Item("3", "T-3", "Visible demand", "~/fake/demand", tuesday, [], "engineer", canView: true));
                items.Add(Item("4", "T-4", "Secret demand", "~/fake/secret-demand", tuesday, [], "engineer", canView: false));
            }

            return Task.FromResult<IReadOnlyList<WorkItemSummary>>([.. items.Where(item => item.StartUtc < query.ToUtc && item.EndUtc > query.FromUtc)]);
        }

        public async Task<IReadOnlyList<WorkItemSummary>> GetAsync(IReadOnlyCollection<string> ids, ClaimsPrincipal viewer, CancellationToken cancellationToken = default)
            => [.. (await ListAsync(new WorkItemQuery { FromUtc = DateTime.MinValue, ToUtc = DateTime.MaxValue, People = [new WorkItemPerson("ana", "u-ana")], IncludeRoleDemands = true }, viewer, cancellationToken)).Where(item => ids.Contains(item.Item.Id))];

        public Task<IReadOnlyList<WorkItemSummary>> SearchAsync(string text, ClaimsPrincipal viewer, int take, CancellationToken cancellationToken = default)
            => Task.FromResult<IReadOnlyList<WorkItemSummary>>([]);

        private static WorkItemSummary Item(string id, string number, string title, string url, DateTime start, IReadOnlyList<WorkItemPerson> assignees, string role, bool canView)
        {
            var item = new WorkItemSummary
            {
                Item = new RecordRef("Fake", id),
                Number = number,
                Title = title,
                Url = url,
                Assignees = assignees,
                WorkRoleId = role,
                StartUtc = start,
                EndUtc = start.AddHours(8),
                EffortMinutes = 240,
                CanView = canView,
            };

            return canView ? item : item.Mask();
        }
    }
}
