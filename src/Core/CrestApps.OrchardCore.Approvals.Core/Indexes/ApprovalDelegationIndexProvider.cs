using CrestApps.OrchardCore.Approvals.Models;
using YesSql.Indexes;

namespace CrestApps.OrchardCore.Approvals.Core.Indexes;

/// <summary>
/// Maps approval delegations to <see cref="ApprovalDelegationIndex"/>.
/// </summary>
public sealed class ApprovalDelegationIndexProvider : IndexProvider<ApprovalDelegation>
{
    /// <summary>
    /// Initializes a new instance of the <see cref="ApprovalDelegationIndexProvider"/> class.
    /// </summary>
    public ApprovalDelegationIndexProvider()
    {
        CollectionName = ApprovalsConstants.CollectionName;
    }

    /// <inheritdoc/>
    public override void Describe(DescribeContext<ApprovalDelegation> context)
        => context
            .For<ApprovalDelegationIndex>()
            .ExclusiveToDocumentType()
            .SingleRecordPerDocument()
            .Map(delegation => new ApprovalDelegationIndex
            {
                ItemId = delegation.ItemId,
                DelegatorUserId = delegation.DelegatorUserId,
                DelegateUserId = delegation.DelegateUserId,
                StartsOn = ApprovalDelegationIndex.Day(delegation.StartsOn),
                EndsOn = ApprovalDelegationIndex.Day(delegation.EndsOn),
                CreatedUtc = delegation.CreatedUtc,
            });
}
