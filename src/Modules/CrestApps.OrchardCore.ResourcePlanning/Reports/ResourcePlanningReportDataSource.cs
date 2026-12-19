using System.Linq.Expressions;
using System.Runtime.CompilerServices;
using CrestApps.OrchardCore.ResourcePlanning.Core.Indexes;
using CrestApps.OrchardCore.ResourcePlanning.Core.Services;
using CrestApps.OrchardCore.ResourcePlanning.Models;
using CrestApps.OrchardCore.ResourcePlanning.Services;
using CrestApps.OrchardCore.Reports.DataSources;
using CrestApps.OrchardCore.Reports.Designer.DataSources;
using CrestApps.OrchardCore.Staff.Models;
using CrestApps.OrchardCore.Staff.Services;
using Microsoft.AspNetCore.Authorization;
using Microsoft.Extensions.Localization;
using OrchardCore.DataSources;
using OrchardCore.Localization;
using OrchardCore.Modules;
using YesSql;
using ISession = YesSql.ISession;

namespace CrestApps.OrchardCore.ResourcePlanning.Reports;

/// <summary>
/// A data set of the Resource Planning data source.
/// </summary>
public interface IResourcePlanningReportDataSet : IRecordDataSet
{
}

/// <summary>
/// The Resource Planning data source, for reports and data pipelines (plan M12 L): the allocations, and each person's
/// capacity, demand and utilization by day. Every data set reads only the people the reader may see
/// (<see cref="IResourcePlanningAccessService"/>).
/// </summary>
public sealed class ResourcePlanningReportDataSource : RecordDataSource, IDataSource
{
    private readonly IResourcePlanningReportDataSet[] _dataSets;

    /// <summary>
    /// Initializes a new instance of the <see cref="ResourcePlanningReportDataSource"/> class.
    /// </summary>
    /// <param name="dataSets">The data sets.</param>
    public ResourcePlanningReportDataSource(IEnumerable<IResourcePlanningReportDataSet> dataSets)
    {
        _dataSets = dataSets.ToArray();
    }

    /// <summary>
    /// Gets the name of the data source.
    /// </summary>
    public static string Name => "ResourcePlanning";

    /// <summary>
    /// Gets the name people see.
    /// </summary>
    public static LocalizationSource DisplayName { get; } = LocalizationSource.Create<ResourcePlanningReportDataSource>("Resource planning");

    /// <summary>
    /// Gets what the data source holds.
    /// </summary>
    public static LocalizationSource Description { get; } = LocalizationSource.Create<ResourcePlanningReportDataSource>("The hours booked of the people the reader may see, and each person's capacity, demand and utilization by day.");

    /// <inheritdoc/>
    protected override IEnumerable<IRecordDataSet> DataSets => _dataSets;
}

/// <summary>
/// One row per allocation of the people the reader may see, and per booking of a work role.
/// </summary>
public sealed class AllocationsDataSet : IndexedReportDataSet<Allocation, AllocationIndex>, IResourcePlanningReportDataSet
{
    /// <summary>
    /// The name of the data set.
    /// </summary>
    public const string DataSetName = "Allocations";

    private readonly IResourcePlanningAccessService _access;

    /// <summary>
    /// Initializes a new instance of the <see cref="AllocationsDataSet"/> class.
    /// </summary>
    public AllocationsDataSet(ISession session, IAuthorizationService authorizationService, IResourcePlanningAccessService access, IStringLocalizer<AllocationsDataSet> stringLocalizer)
        : base(
            new DataSetDescriptor(DataSetName, stringLocalizer["Allocations"], stringLocalizer["One row per allocation: the person or work role, the work, the dates, the hours, whether they are tentative or confirmed, whether they still book time, and whether the person is over capacity on one of its days."]),
            session,
            authorizationService,
            ResourcePlanningConstants.CollectionName,
            ResourcePlanningPermissions.ViewResourcePlans)
    {
        _access = access;

        var S = stringLocalizer;
        var allocation = S["Allocation"].Value;

        AddField("AllocationId", S["Allocation ID"], DataFieldType.Text, row => row.ItemId, allocation).Identifier();
        AddField(nameof(Allocation.StaffMemberId), S["Staff member ID"], DataFieldType.Text, row => row.StaffMemberId, allocation).Identifier();
        AddField(nameof(Allocation.WorkRoleId), S["Work role ID"], DataFieldType.Text, row => row.WorkRoleId, allocation).Identifier();
        AddField("WorkItemKind", S["Kind of work"], DataFieldType.Text, row => row.WorkItem.IsEmpty ? null : row.WorkItem.Kind, allocation);
        AddField("WorkItemId", S["Work ID"], DataFieldType.Text, row => row.WorkItem.IsEmpty ? null : row.WorkItem.Id, allocation).Identifier();
        AddField(nameof(Allocation.Kind), S["Booking"], DataFieldType.Text, row => row.Kind.ToString(), allocation);
        AddField(nameof(Allocation.Status), S["Status"], DataFieldType.Text, row => row.Status.ToString(), allocation);
        AddField(nameof(Allocation.StartDate), S["First day"], DataFieldType.Date, row => row.StartDate.ToDateTime(TimeOnly.MinValue), allocation);
        AddField(nameof(Allocation.EndDate), S["Last day"], DataFieldType.Date, row => row.EndDate.ToDateTime(TimeOnly.MinValue), allocation);
        AddField("HoursPerDay", S["Hours a day"], DataFieldType.Decimal, row => row.MinutesPerDay is { } minutes ? Math.Round(minutes / 60m, 2) : null, allocation);
        AddField("TotalHours", S["Hours in all"], DataFieldType.Decimal, row => row.TotalMinutes is { } minutes ? Math.Round(minutes / 60m, 2) : null, allocation);
        AddField(nameof(Allocation.Conflict), S["Over capacity"], DataFieldType.Boolean, row => row.Conflict, allocation);
        AddField(nameof(Allocation.OverrideReason), S["Override reason"], DataFieldType.Text, row => row.OverrideReason, allocation);
        AddField(nameof(Allocation.ReleaseReason), S["Release reason"], DataFieldType.Text, row => row.ReleaseReason, allocation);
        AddField(nameof(Allocation.CreatedUtc), S["Booked"], DataFieldType.DateTime, row => row.CreatedUtc, allocation);

        CompleteDescription();
    }

    /// <inheritdoc/>
    protected override (string Field, Expression<Func<AllocationIndex, DateTime>> Column)? DateColumn
        => (nameof(Allocation.StartDate), index => index.StartDate);

    /// <inheritdoc/>
    protected override IReadOnlyDictionary<string, Expression<Func<AllocationIndex, string>>> KeyColumns =>
        new Dictionary<string, Expression<Func<AllocationIndex, string>>>(StringComparer.Ordinal)
        {
            ["AllocationId"] = index => index.ItemId,
            [nameof(Allocation.StaffMemberId)] = index => index.StaffMemberId,
            [nameof(Allocation.WorkRoleId)] = index => index.WorkRoleId,
        };

    /// <inheritdoc/>
    protected override void DescribeColumns(ReportIndexConditions<AllocationIndex> columns)
    {
        columns.Text(nameof(Allocation.Status), nameof(AllocationIndex.Status));
        columns.Text(nameof(Allocation.Kind), nameof(AllocationIndex.Kind));
    }

    /// <inheritdoc/>
    protected override async Task<Func<IQueryIndex<AllocationIndex>, IQueryIndex<AllocationIndex>>> RestrictAsync(DataSourceContext context, CancellationToken cancellationToken)
    {
        if (await _access.GetScopeAsync(context?.User, cancellationToken) is not { } scope)
        {
            return null;
        }

        var predicate = AllocationScopeFilter.ToPredicate(scope);

        return rows => rows.Where(predicate);
    }
}

/// <summary>
/// A row of the capacity data set: one person on one of their dates.
/// </summary>
/// <param name="Person">The person.</param>
/// <param name="Cell">The date.</param>
public sealed record CapacityDayRow(PersonCapacity Person, CapacityCell Cell);

/// <summary>
/// One row per person the reader may see and per day: capacity, demand (allocations and scheduled work), confirmed
/// demand, utilization and whether the day is over capacity. It covers the days its Date condition asks for, at most
/// <see cref="MaxDays"/>, else the next four weeks.
/// </summary>
public sealed class CapacityDaysDataSet : RecordDataSet<CapacityDayRow>, IResourcePlanningReportDataSet
{
    /// <summary>
    /// The name of the data set.
    /// </summary>
    public const string DataSetName = "CapacityDays";

    /// <summary>
    /// The most days the data set covers.
    /// </summary>
    public const int MaxDays = 92;

    private const int MaxPeople = 500;

    private readonly IResourcePlanningAccessService _access;
    private readonly ICapacityService _capacity;
    private readonly IStaffMemberManager _staff;
    private readonly IClock _clock;

    /// <summary>
    /// Initializes a new instance of the <see cref="CapacityDaysDataSet"/> class.
    /// </summary>
    public CapacityDaysDataSet(IResourcePlanningAccessService access, ICapacityService capacity, IStaffMemberManager staff, IClock clock, IStringLocalizer<CapacityDaysDataSet> stringLocalizer)
        : base(new DataSetDescriptor(
            DataSetName,
            stringLocalizer["Capacity by day"],
            stringLocalizer["One row per person and day: the minutes they can work, the minutes booked or scheduled, the confirmed minutes, utilization and whether the day is over capacity. A Date condition picks the days (at most 92); without one, the next four weeks."]))
    {
        _access = access;
        _capacity = capacity;
        _staff = staff;
        _clock = clock;

        var S = stringLocalizer;
        var person = S["Person"].Value;
        var day = S["Day"].Value;

        AddField("StaffMemberId", S["Staff member ID"], DataFieldType.Text, row => row.Person.StaffMemberId, person);
        AddField("StaffMemberName", S["Name"], DataFieldType.Text, row => row.Person.DisplayName, person);
        AddField("UtilizationTargetPercent", S["Utilization target (%)"], DataFieldType.Integer, row => (long)row.Person.UtilizationTargetPercent, person);
        AddField("Date", S["Date"], DataFieldType.Date, row => row.Cell.Date.ToDateTime(TimeOnly.MinValue), day);
        AddField("WorkingDay", S["Working day"], DataFieldType.Boolean, row => row.Cell.IsWorkingDay, day);
        AddField("CapacityHours", S["Capacity hours"], DataFieldType.Decimal, row => Math.Round(row.Cell.CapacityMinutes / 60m, 2), day);
        AddField("DemandHours", S["Demand hours"], DataFieldType.Decimal, row => Math.Round(row.Cell.DemandMinutes / 60m, 2), day);
        AddField("ConfirmedHours", S["Confirmed hours"], DataFieldType.Decimal, row => Math.Round(row.Cell.HardDemandMinutes / 60m, 2), day);
        AddField("UtilizationPercent", S["Utilization (%)"], DataFieldType.Decimal, row => CapacityResult.Utilization(row.Cell.DemandMinutes, row.Cell.CapacityMinutes), day);
        AddField("Overallocated", S["Over capacity"], DataFieldType.Boolean, row => row.Cell.IsOverallocated, day);

        Descriptor.DefaultDateField = "Date";
    }

    /// <inheritdoc/>
    public override async Task<bool> CanReadAsync(DataSourceContext context, CancellationToken cancellationToken = default)
        => await _access.GetScopeAsync(context?.User, cancellationToken) is not null;

    /// <inheritdoc/>
    protected override async IAsyncEnumerable<CapacityDayRow> LoadAsync(DataSourceQuery query, [EnumeratorCancellation] CancellationToken cancellationToken)
    {
        ArgumentNullException.ThrowIfNull(query);

        if (await _access.GetScopeAsync(query.Context?.User, cancellationToken) is not { } scope)
        {
            yield break;
        }

        var (fromDate, toDate) = DataConditions.DateRange(query.Conditions ?? [], "Date");
        var from = fromDate.HasValue ? DateOnly.FromDateTime(fromDate.Value) : DateOnly.FromDateTime(_clock.UtcNow);
        var to = toDate.HasValue ? DateOnly.FromDateTime(toDate.Value) : from.AddDays(27);

        if (to < from)
        {
            yield break;
        }

        if (to.DayNumber - from.DayNumber >= MaxDays)
        {
            to = from.AddDays(MaxDays - 1);
        }

        IReadOnlyCollection<string> people = scope.All
            ? [.. (await _staff.SearchAsync(new StaffQuery { Status = StaffStatus.Active }, 0, MaxPeople, cancellationToken)).Items.Select(member => member.ItemId)]
            : scope.StaffMemberIds;

        foreach (var person in await _capacity.GetCapacityAsync(people, from, to, new CapacityOptions { IncludeWorkItems = true, Viewer = query.Context?.User }, cancellationToken))
        {
            foreach (var cell in person.Result.Cells)
            {
                yield return new CapacityDayRow(person, cell);
            }
        }
    }
}
