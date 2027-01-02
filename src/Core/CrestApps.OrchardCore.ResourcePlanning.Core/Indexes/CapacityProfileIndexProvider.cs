using CrestApps.OrchardCore.ResourcePlanning.Models;
using YesSql.Indexes;

namespace CrestApps.OrchardCore.ResourcePlanning.Core.Indexes;

/// <summary>
/// Maps <see cref="CapacityProfile"/> to <see cref="CapacityProfileIndex"/>.
/// </summary>
public sealed class CapacityProfileIndexProvider : IndexProvider<CapacityProfile>
{
    /// <summary>
    /// Initializes a new instance of the <see cref="CapacityProfileIndexProvider"/> class.
    /// </summary>
    public CapacityProfileIndexProvider()
    {
        CollectionName = ResourcePlanningConstants.CollectionName;
    }

    /// <inheritdoc/>
    public override void Describe(DescribeContext<CapacityProfile> context)
        => context.For<CapacityProfileIndex>()
            .ExclusiveToDocumentType()
            .SingleRecordPerDocument()
            .Map(profile => new CapacityProfileIndex
            {
                ItemId = profile.ItemId,
                StaffMemberId = profile.StaffMemberId,
                Source = profile.Source.ToString(),
            });
}
