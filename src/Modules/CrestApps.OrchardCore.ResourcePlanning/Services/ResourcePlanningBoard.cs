using System.Globalization;
using System.Security.Claims;
using CrestApps.Core;
using CrestApps.OrchardCore.Calendars;
using CrestApps.OrchardCore.Rates.Models;
using CrestApps.OrchardCore.Records;
using CrestApps.OrchardCore.ResourcePlanning.Core.Capacity;
using CrestApps.OrchardCore.ResourcePlanning.Core.Services;
using CrestApps.OrchardCore.ResourcePlanning.Models;
using CrestApps.OrchardCore.Skills.Models;
using CrestApps.OrchardCore.Skills.Services;
using CrestApps.OrchardCore.Staff.Models;
using CrestApps.OrchardCore.Staff.Services;
using OrchardCore.Settings;

namespace CrestApps.OrchardCore.ResourcePlanning.Services;

/// <summary>
/// How the board groups dates into columns.
/// </summary>
public enum BoardGranularity
{
    /// <summary>One column a day.</summary>
    Day,

    /// <summary>One column a week, Monday first.</summary>
    Week,

    /// <summary>One column a month.</summary>
    Month,
}

/// <summary>
/// What the planning board shows: a range of weeks, how dates are grouped, and the filters.
/// </summary>
public sealed class BoardQuery
{
    /// <summary>The most weeks the board shows.</summary>
    public const int MaxWeeks = 26;

    /// <summary>The most people the board shows.</summary>
    public const int MaxPeople = 500;

    /// <summary>Gets or sets the Monday the board starts on.</summary>
    public DateOnly Start { get; set; }

    /// <summary>Gets or sets how many weeks it shows.</summary>
    public int Weeks { get; set; } = 4;

    /// <summary>Gets or sets how dates are grouped.</summary>
    public BoardGranularity Granularity { get; set; } = BoardGranularity.Week;

    /// <summary>Gets or sets the team people must belong to, or <see langword="null"/>.</summary>
    public string TeamId { get; set; }

    /// <summary>Gets or sets the skill people must hold, or <see langword="null"/>.</summary>
    public string SkillId { get; set; }

    /// <summary>Gets or sets the work role people fill by default and role demands need, or <see langword="null"/>.</summary>
    public string WorkRoleId { get; set; }

    /// <summary>Gets or sets the account the work is for, or <see langword="null"/>.</summary>
    public string AccountId { get; set; }

    /// <summary>Gets or sets the record the work belongs to (such as a project), or an empty reference.</summary>
    public RecordRef Parent { get; set; }

    /// <summary>Gets the last date shown.</summary>
    public DateOnly End => Start.AddDays((7 * Math.Clamp(Weeks, 1, MaxWeeks)) - 1);
}

/// <summary>
/// The planning board: people by time, with their capacity, demand and the work in each column, and the demand for work
/// roles nobody fills yet.
/// </summary>
public sealed class Board
{
    /// <summary>Gets or sets the query it answers.</summary>
    public BoardQuery Query { get; set; }

    /// <summary>Gets or sets the columns, in order.</summary>
    public IReadOnlyList<BoardColumn> Columns { get; set; } = [];

    /// <summary>Gets or sets a row per person.</summary>
    public IReadOnlyList<BoardPersonRow> People { get; set; } = [];

    /// <summary>Gets or sets a row per work role with demand nobody fills yet.</summary>
    public IReadOnlyList<BoardRoleRow> Roles { get; set; } = [];

    /// <summary>Gets or sets whether the people were cut to <see cref="BoardQuery.MaxPeople"/>.</summary>
    public bool Truncated { get; set; }
}

/// <summary>
/// A column of the board: a range of dates.
/// </summary>
/// <param name="Start">The first date.</param>
/// <param name="End">The last date.</param>
/// <param name="Label">What its header says.</param>
public sealed record BoardColumn(DateOnly Start, DateOnly End, string Label)
{
    /// <summary>
    /// Gets whether a date is in the column.
    /// </summary>
    /// <param name="date">The date.</param>
    /// <returns>Whether it is.</returns>
    public bool Contains(DateOnly date) => date >= Start && date <= End;
}

/// <summary>
/// A person's row: their capacity and demand in each column.
/// </summary>
public sealed class BoardPersonRow
{
    /// <summary>Gets or sets the staff member.</summary>
    public string StaffMemberId { get; set; }

    /// <summary>Gets or sets the name.</summary>
    public string Name { get; set; }

    /// <summary>Gets or sets the person's utilization target, in percent.</summary>
    public int TargetPercent { get; set; }

    /// <summary>Gets or sets why the person's capacity can't be worked out, or <see langword="null"/>.</summary>
    public string Error { get; set; }

    /// <summary>Gets or sets a cell per column.</summary>
    public IReadOnlyList<BoardCell> Cells { get; set; } = [];

    /// <summary>Gets the capacity of the row.</summary>
    public int CapacityMinutes => Cells.Sum(cell => cell.CapacityMinutes);

    /// <summary>Gets the demand of the row.</summary>
    public int DemandMinutes => Cells.Sum(cell => cell.DemandMinutes);

    /// <summary>Gets the utilization of the row.</summary>
    public decimal? UtilizationPercent => CapacityResult.Utilization(DemandMinutes, CapacityMinutes);
}

/// <summary>
/// A person in a column: capacity, demand, and the work behind the demand.
/// </summary>
public sealed class BoardCell
{
    /// <summary>Gets or sets the column.</summary>
    public BoardColumn Column { get; set; }

    /// <summary>Gets or sets the minutes the person can work.</summary>
    public int CapacityMinutes { get; set; }

    /// <summary>Gets or sets the minutes booked or scheduled.</summary>
    public int DemandMinutes { get; set; }

    /// <summary>Gets or sets the confirmed minutes.</summary>
    public int HardMinutes { get; set; }

    /// <summary>Gets or sets whether a day of the column is over capacity.</summary>
    public bool Overallocated { get; set; }

    /// <summary>Gets or sets the work in the column.</summary>
    public IReadOnlyList<BoardItem> Items { get; set; } = [];

    /// <summary>Gets the utilization of the cell.</summary>
    public decimal? UtilizationPercent => CapacityResult.Utilization(DemandMinutes, CapacityMinutes);

    /// <summary>
    /// Gets how full the cell is: off (no capacity, no demand), free, light, busy, full or over.
    /// </summary>
    public string Level
        => Overallocated || (CapacityMinutes == 0 && DemandMinutes > 0)
            ? "over"
            : CapacityMinutes == 0
                ? "off"
                : UtilizationPercent switch
                {
                    0 => "free",
                    < 50 => "light",
                    < 85 => "busy",
                    _ => "full",
                };
}

/// <summary>
/// A piece of work on the board, as the viewer may see it.
/// </summary>
public sealed class BoardItem
{
    /// <summary>Gets or sets the work, or an empty reference for time held without work.</summary>
    public RecordRef WorkItem { get; set; }

    /// <summary>Gets or sets what the viewer may read of it: its number and title, or <see langword="null"/> when masked.</summary>
    public string Title { get; set; }

    /// <summary>Gets or sets its address, or <see langword="null"/> when masked.</summary>
    public string Url { get; set; }

    /// <summary>Gets or sets the allocation behind it, or <see langword="null"/> for scheduled work.</summary>
    public string AllocationId { get; set; }

    /// <summary>Gets or sets how firmly it is booked.</summary>
    public AllocationKind Kind { get; set; }

    /// <summary>Gets whether the viewer may not see what it is: it shows as busy.</summary>
    public bool Masked => Title is null;
}

/// <summary>
/// The demand of a work role nobody fills yet: role demands of the work item sources and bookings of the role.
/// </summary>
public sealed class BoardRoleRow
{
    /// <summary>Gets or sets the work role.</summary>
    public string WorkRoleId { get; set; }

    /// <summary>Gets or sets its name.</summary>
    public string Name { get; set; }

    /// <summary>Gets or sets the minutes needed in each column.</summary>
    public IReadOnlyList<int> Minutes { get; set; } = [];

    /// <summary>Gets or sets the work that needs the role, to book someone for.</summary>
    public IReadOnlyList<BoardRoleDemand> Demands { get; set; } = [];
}

/// <summary>
/// A piece of work that needs a work role.
/// </summary>
public sealed class BoardRoleDemand
{
    /// <summary>Gets or sets the work, or an empty reference for a booking of the role without work.</summary>
    public RecordRef WorkItem { get; set; }

    /// <summary>Gets or sets its number and title, or <see langword="null"/> when masked.</summary>
    public string Title { get; set; }

    /// <summary>Gets or sets its address, or <see langword="null"/> when masked.</summary>
    public string Url { get; set; }

    /// <summary>Gets or sets its first date.</summary>
    public DateOnly Start { get; set; }

    /// <summary>Gets or sets its last date.</summary>
    public DateOnly End { get; set; }

    /// <summary>Gets or sets the minutes it needs.</summary>
    public int Minutes { get; set; }

    /// <summary>Gets or sets the booking of the role, or <see langword="null"/> for a role demand of a source.</summary>
    public string AllocationId { get; set; }
}

/// <summary>
/// Builds the planning board (plan M12 H): the people the viewer may see, narrowed by team, skill and work role; their
/// capacity and demand from the capacity service in each column, or only those with work for an account or a parent record; the work behind each cell, masked through each work
/// item source where the viewer may not see it; and the demand of work roles nobody fills yet.
/// </summary>
public sealed class ResourcePlanningBoardService
{
    private readonly IResourcePlanningAccessService _access;
    private readonly ICapacityService _capacity;
    private readonly IWorkItemDirectory _workItems;
    private readonly AllocationStore _allocations;
    private readonly IStaffMemberManager _staff;
    private readonly IStaffDirectory _directory;
    private readonly ISkillAssignmentService _skills;
    private readonly ResourcePlanningLabels _labels;
    private readonly ISiteService _siteService;

    /// <summary>
    /// Initializes a new instance of the <see cref="ResourcePlanningBoardService"/> class.
    /// </summary>
    public ResourcePlanningBoardService(
        IResourcePlanningAccessService access,
        ICapacityService capacity,
        IWorkItemDirectory workItems,
        AllocationStore allocations,
        IStaffMemberManager staff,
        IStaffDirectory directory,
        ISkillAssignmentService skills,
        ResourcePlanningLabels labels,
        ISiteService siteService)
    {
        _access = access;
        _capacity = capacity;
        _workItems = workItems;
        _allocations = allocations;
        _staff = staff;
        _directory = directory;
        _skills = skills;
        _labels = labels;
        _siteService = siteService;
    }

    /// <summary>
    /// Builds the board for a viewer.
    /// </summary>
    /// <param name="query">The range and filters.</param>
    /// <param name="viewer">Who looks.</param>
    /// <param name="cancellationToken">A token to cancel the work.</param>
    /// <returns>The board, or <see langword="null"/> when the viewer may see no plan.</returns>
    public async Task<Board> BuildAsync(BoardQuery query, ClaimsPrincipal viewer, CancellationToken cancellationToken = default)
    {
        ArgumentNullException.ThrowIfNull(query);

        if (await _access.GetScopeAsync(viewer, cancellationToken) is not { } scope)
        {
            return null;
        }

        query.Weeks = Math.Clamp(query.Weeks, 1, BoardQuery.MaxWeeks);

        var from = query.Start;
        var to = query.End;
        var columns = Columns(from, to, query.Granularity);
        var (people, truncated) = await PeopleAsync(scope, query, cancellationToken);
        var capacities = await _capacity.GetCapacityAsync([.. people.Select(member => member.ItemId)], from, to, new CapacityOptions { IncludeWorkItems = true, Viewer = viewer }, cancellationToken);
        var allocationItems = capacities.SelectMany(person => person.Demands).Where(demand => !demand.WorkItem.IsEmpty).Select(demand => demand.WorkItem).ToHashSet();
        var summaries = (await _workItems.GetAsync(allocationItems, viewer, cancellationToken)).ToDictionary();

        foreach (var item in capacities.SelectMany(person => person.WorkItems))
        {
            summaries.TryAdd(item.Item, item);
        }

        var narrowed = Narrowed(query);
        var rows = new List<BoardPersonRow>();

        foreach (var person in capacities)
        {
            var demands = person.Demands;

            if (narrowed && !demands.Any(demand => Matches(summaries.GetValueOrDefault(demand.WorkItem), query)))
            {
                continue;
            }

            rows.Add(Row(person, columns, summaries));
        }

        return new Board
        {
            Query = query,
            Columns = columns,
            People = [.. rows.OrderBy(row => row.Name, StringComparer.CurrentCultureIgnoreCase)],
            Roles = await RolesAsync(scope, query, columns, viewer, cancellationToken),
            Truncated = truncated,
        };
    }

    /// <summary>
    /// Gets the Monday of the week a date is in.
    /// </summary>
    /// <param name="date">The date.</param>
    /// <returns>The Monday.</returns>
    public static DateOnly MondayOf(DateOnly date)
        => date.AddDays(-(((int)date.DayOfWeek + 6) % 7));

    /// <summary>
    /// Groups a range of dates into the board's columns.
    /// </summary>
    /// <param name="from">The first date.</param>
    /// <param name="to">The last date.</param>
    /// <param name="granularity">How dates are grouped.</param>
    /// <returns>The columns.</returns>
    public static IReadOnlyList<BoardColumn> Columns(DateOnly from, DateOnly to, BoardGranularity granularity)
    {
        var culture = CultureInfo.CurrentCulture;
        var columns = new List<BoardColumn>();

        for (var start = from; start <= to;)
        {
            var end = granularity switch
            {
                BoardGranularity.Day => start,
                BoardGranularity.Week => Min(start.AddDays(6 - (((int)start.DayOfWeek + 6) % 7)), to),
                _ => Min(new DateOnly(start.Year, start.Month, 1).AddMonths(1).AddDays(-1), to),
            };
            var label = granularity switch
            {
                BoardGranularity.Day => start.ToString("ddd d", culture),
                BoardGranularity.Week => start.ToString("MMM d", culture),
                _ => start.ToString("MMM yyyy", culture),
            };

            columns.Add(new BoardColumn(start, end, label));
            start = end.AddDays(1);
        }

        return columns;
    }

    /// <summary>
    /// Builds a person's row from their capacity: the cells of each column, and the work behind them.
    /// </summary>
    /// <param name="person">The person's capacity and demand.</param>
    /// <param name="columns">The columns.</param>
    /// <param name="summaries">The work, as the viewer may see it, by reference.</param>
    /// <returns>The row.</returns>
    public static BoardPersonRow Row(PersonCapacity person, IReadOnlyList<BoardColumn> columns, IReadOnlyDictionary<RecordRef, WorkItemSummary> summaries)
    {
        ArgumentNullException.ThrowIfNull(person);
        ArgumentNullException.ThrowIfNull(columns);

        var cells = person.Result.Failed ? [] : person.Result.Cells;
        var byColumn = new List<BoardCell>(columns.Count);

        foreach (var column in columns)
        {
            var inColumn = cells.Where(cell => column.Contains(cell.Date)).ToList();
            var items = person.Demands
                .Where(demand => demand.Start <= column.End && demand.End >= column.Start)
                .Select(demand => Item(demand, summaries))
                .ToList();

            byColumn.Add(new BoardCell
            {
                Column = column,
                CapacityMinutes = inColumn.Sum(cell => cell.CapacityMinutes),
                DemandMinutes = inColumn.Sum(cell => cell.DemandMinutes),
                HardMinutes = inColumn.Sum(cell => cell.HardDemandMinutes),
                Overallocated = inColumn.Any(cell => cell.IsOverallocated),
                Items = items,
            });
        }

        return new BoardPersonRow
        {
            StaffMemberId = person.StaffMemberId,
            Name = person.DisplayName ?? person.StaffMemberId,
            TargetPercent = person.UtilizationTargetPercent,
            Error = person.Result.Error,
            Cells = byColumn,
        };
    }

    private static BoardItem Item(CapacityDemand demand, IReadOnlyDictionary<RecordRef, WorkItemSummary> summaries)
    {
        var summary = demand.WorkItem.IsEmpty ? null : summaries?.GetValueOrDefault(demand.WorkItem);
        var visible = demand.WorkItem.IsEmpty || summary is { CanView: true };

        return new BoardItem
        {
            WorkItem = demand.WorkItem,
            Title = !visible ? null : summary is null ? string.Empty : $"{summary.Number} {summary.Title}".Trim(),
            Url = visible ? summary?.Url : null,
            AllocationId = demand.WorkItem == default || demand.Id != demand.WorkItem.ToString() ? demand.Id : null,
            Kind = demand.Kind,
        };
    }

    private async Task<(IReadOnlyList<StaffMember> People, bool Truncated)> PeopleAsync(ResourcePlanScope scope, BoardQuery query, CancellationToken cancellationToken)
    {
        List<StaffMember> people;

        if (scope.All)
        {
            people = [.. (await _staff.SearchAsync(new StaffQuery { Status = StaffStatus.Active, TeamId = query.TeamId }, 0, BoardQuery.MaxPeople + 1, cancellationToken)).Items];
        }
        else
        {
            people = [.. (await _directory.GetAsync(scope.StaffMemberIds, cancellationToken)).Values.Where(member => member.Status == StaffStatus.Active)];

            if (!string.IsNullOrEmpty(query.TeamId))
            {
                var members = (await _staff.ListByTeamInRangeAsync(query.TeamId, query.Start, query.End, cancellationToken)).Select(member => member.ItemId).ToHashSet(StringComparer.Ordinal);

                people = [.. people.Where(member => members.Contains(member.ItemId))];
            }
        }

        if (!string.IsNullOrEmpty(query.SkillId))
        {
            var holders = new HashSet<string>(StringComparer.Ordinal);

            foreach (var assignment in await _skills.FindHoldersAsync(query.SkillId, 0, query.Start, null, cancellationToken))
            {
                holders.Add(assignment.Subject.Key);
            }

            people = [.. people.Where(member => holders.Contains(SkillSubject.Staff(member.ItemId).Key) || (!string.IsNullOrEmpty(member.UserId) && holders.Contains(SkillSubject.User(member.UserId).Key)))];
        }

        if (!string.IsNullOrEmpty(query.WorkRoleId))
        {
            people = [.. people.Where(member => member.TryGet<StaffWorkRole>(out var role) && role?.DefaultWorkRoleId == query.WorkRoleId)];
        }

        var truncated = people.Count > BoardQuery.MaxPeople;

        return ([.. people.Take(BoardQuery.MaxPeople)], truncated);
    }

    private async Task<IReadOnlyList<BoardRoleRow>> RolesAsync(ResourcePlanScope scope, BoardQuery query, IReadOnlyList<BoardColumn> columns, ClaimsPrincipal viewer, CancellationToken cancellationToken)
    {
        var settings = await _siteService.GetSettingsAsync<ResourcePlanningSettings>();
        var zone = (await _siteService.GetSiteSettingsAsync()).TimeZoneId;
        var calendar = new CapacityInput
        {
            TimeZoneId = zone,
            ContractMinutesPerDay = 1,
            WorkDays = [.. settings.DefaultWorkDays ?? []],
        };
        var demands = new List<(string RoleId, BoardRoleDemand Demand, CapacityDemand Spread)>();
        var items = await _workItems.ListAsync(new WorkItemQuery
        {
            FromUtc = query.Start.AddDays(-1).ToDateTime(TimeOnly.MinValue, DateTimeKind.Utc),
            ToUtc = query.End.AddDays(2).ToDateTime(TimeOnly.MinValue, DateTimeKind.Utc),
            IncludeRoleDemands = true,
            WorkRoleIds = string.IsNullOrEmpty(query.WorkRoleId) ? [] : [query.WorkRoleId],
            AccountId = query.AccountId,
            Parent = query.Parent,
        }, viewer, cancellationToken);

        foreach (var item in items.Where(item => item.IsRoleDemand && item.EffortMinutes > 0))
        {
            var spread = DefaultCapacityService.ScheduledWork(item, zone);

            demands.Add((item.WorkRoleId, new BoardRoleDemand
            {
                WorkItem = item.Item,
                Title = item.CanView ? $"{item.Number} {item.Title}".Trim() : null,
                Url = item.CanView ? item.Url : null,
                Start = spread.Start,
                End = spread.End,
                Minutes = item.EffortMinutes,
            }, spread));
        }

        if (!Narrowed(query))
        {
            var bookings = (await _allocations.ListRoleBookingsAsync(query.Start, query.End, cancellationToken))
                .Where(booking => string.IsNullOrEmpty(query.WorkRoleId) || booking.WorkRoleId == query.WorkRoleId)
                .ToList();

            await _labels.LoadAsync(bookings, viewer, cancellationToken);

            foreach (var booking in bookings.Where(booking => scope.Allows(booking.StaffMemberId)))
            {
                var work = _labels.WorkItem(booking.WorkItem);

                demands.Add((booking.WorkRoleId, new BoardRoleDemand
                {
                    WorkItem = booking.WorkItem,
                    Title = booking.WorkItem.IsEmpty ? string.Empty : work is { CanView: true } ? $"{work.Number} {work.Title}".Trim() : null,
                    Url = work is { CanView: true } ? work.Url : null,
                    Start = booking.StartDate,
                    End = booking.EndDate,
                    Minutes = booking.TotalMinutes ?? 0,
                    AllocationId = booking.ItemId,
                }, booking.ToDemand()));
            }
        }

        var rows = new List<BoardRoleRow>();

        foreach (var group in demands.GroupBy(demand => demand.RoleId, StringComparer.Ordinal))
        {
            var minutes = new int[columns.Count];

            foreach (var (_, _, spread) in group)
            {
                spread.SpreadOverAnyDay = true;

                foreach (var (date, value) in CapacityCalculator.Spread(calendar, spread) ?? [])
                {
                    for (var index = 0; index < columns.Count; index++)
                    {
                        if (columns[index].Contains(date))
                        {
                            minutes[index] += value;
                        }
                    }
                }
            }

            rows.Add(new BoardRoleRow
            {
                WorkRoleId = group.Key,
                Name = await _labels.RoleNameAsync(group.Key, cancellationToken),
                Minutes = minutes,
                Demands = [.. group.Select(demand => demand.Demand).OrderBy(demand => demand.Start)],
            });
        }

        return [.. rows.OrderBy(row => row.Name, StringComparer.CurrentCultureIgnoreCase)];
    }

    private static bool Narrowed(BoardQuery query)
        => !string.IsNullOrEmpty(query.AccountId) || !query.Parent.IsEmpty;

    private static bool Matches(WorkItemSummary item, BoardQuery query)
        => item is { CanView: true }
            && (string.IsNullOrEmpty(query.AccountId) || item.AccountId == query.AccountId)
            && (query.Parent.IsEmpty || item.Parent == query.Parent);

    private static DateOnly Min(DateOnly first, DateOnly second)
        => first < second ? first : second;
}
