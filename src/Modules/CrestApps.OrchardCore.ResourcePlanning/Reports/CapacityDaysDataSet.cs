using System.Runtime.CompilerServices;
using CrestApps.OrchardCore.ResourcePlanning.Models;
using CrestApps.OrchardCore.ResourcePlanning.Services;
using CrestApps.OrchardCore.Reports.Designer.DataSources;
using CrestApps.OrchardCore.Staff.Models;
using CrestApps.OrchardCore.Staff.Services;
using Microsoft.Extensions.Localization;
using OrchardCore.DataSources;
using OrchardCore.Modules;
using ISession = YesSql.ISession;

namespace CrestApps.OrchardCore.ResourcePlanning.Reports;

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
