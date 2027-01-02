using System.Linq.Expressions;
using CrestApps.OrchardCore.ResourcePlanning.Core.Indexes;
using CrestApps.OrchardCore.ResourcePlanning.Core.Services;
using CrestApps.OrchardCore.ResourcePlanning.Models;
using CrestApps.OrchardCore.ResourcePlanning.Services;
using CrestApps.OrchardCore.Reports.DataSources;
using CrestApps.OrchardCore.Reports.Designer.DataSources;
using Microsoft.AspNetCore.Authorization;
using Microsoft.Extensions.Localization;
using OrchardCore.DataSources;
using OrchardCore.Modules;
using YesSql;
using ISession = YesSql.ISession;

namespace CrestApps.OrchardCore.ResourcePlanning.Reports;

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
