using CrestApps.OrchardCore.ResourcePlanning.Models;
using YesSql.Indexes;

namespace CrestApps.OrchardCore.ResourcePlanning.Core.Indexes;

/// <summary>
/// Maps <see cref="Allocation"/> to <see cref="AllocationIndex"/>.
/// </summary>
public sealed class AllocationIndexProvider : IndexProvider<Allocation>
{
    /// <summary>
    /// Initializes a new instance of the <see cref="AllocationIndexProvider"/> class.
    /// </summary>
    public AllocationIndexProvider()
    {
        CollectionName = ResourcePlanningConstants.CollectionName;
    }

    /// <inheritdoc/>
    public override void Describe(DescribeContext<Allocation> context)
        => context.For<AllocationIndex>()
            .ExclusiveToDocumentType()
            .SingleRecordPerDocument()
            .Map(allocation => new AllocationIndex
            {
                ItemId = allocation.ItemId,
                StaffMemberId = allocation.StaffMemberId,
                WorkRoleId = allocation.WorkRoleId,
                WorkItemKind = allocation.WorkItem.IsEmpty ? null : allocation.WorkItem.Kind,
                WorkItemId = allocation.WorkItem.IsEmpty ? null : allocation.WorkItem.Id,
                StartDate = AllocationDates.ToColumn(allocation.StartDate),
                EndDate = AllocationDates.ToColumn(allocation.EndDate),
                Kind = allocation.Kind.ToString(),
                Status = allocation.Status.ToString(),
                Conflict = allocation.Conflict,
                IdempotencyKey = allocation.IdempotencyKey,
                CreatedUtc = allocation.CreatedUtc,
            });
}
