using CrestApps.OrchardCore.FollowUps.Core.Models;
using YesSql.Indexes;

namespace CrestApps.OrchardCore.FollowUps.Core.Indexes;

/// <summary>
/// Maps a requested change to its <see cref="FollowUpRequestedChangeIndex"/>.
/// </summary>
public sealed class FollowUpRequestedChangeIndexProvider : IndexProvider<FollowUpRequestedChange>
{
    /// <summary>
    /// Initializes a new instance of the <see cref="FollowUpRequestedChangeIndexProvider"/> class.
    /// </summary>
    public FollowUpRequestedChangeIndexProvider()
    {
        CollectionName = FollowUpsConstants.CollectionName;
    }

    /// <inheritdoc/>
    public override void Describe(DescribeContext<FollowUpRequestedChange> context)
    {
        context
            .For<FollowUpRequestedChangeIndex>()
            .ExclusiveToDocumentType()
            .SingleRecordPerDocument()
            .Map(change => new FollowUpRequestedChangeIndex
            {
                ItemId = change.ItemId,
                FollowUpId = change.FollowUpId,
                RequestedUtc = change.RequestedUtc,
            });
    }
}
