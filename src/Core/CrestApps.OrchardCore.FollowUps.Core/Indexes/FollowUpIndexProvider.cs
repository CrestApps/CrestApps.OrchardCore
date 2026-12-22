using CrestApps.OrchardCore.FollowUps.Models;
using YesSql.Indexes;

namespace CrestApps.OrchardCore.FollowUps.Core.Indexes;

/// <summary>
/// Maps a follow-up to its <see cref="FollowUpIndex"/>.
/// </summary>
public sealed class FollowUpIndexProvider : IndexProvider<FollowUp>
{
    /// <summary>
    /// Initializes a new instance of the <see cref="FollowUpIndexProvider"/> class.
    /// </summary>
    public FollowUpIndexProvider()
    {
        CollectionName = FollowUpsConstants.CollectionName;
    }

    /// <inheritdoc/>
    public override void Describe(DescribeContext<FollowUp> context)
    {
        context
            .For<FollowUpIndex>()
            .ExclusiveToDocumentType()
            .SingleRecordPerDocument()
            .Map(followUp => new FollowUpIndex
            {
                ItemId = followUp.ItemId,
                Kind = followUp.Kind,
                Subject = followUp.Subject.ToString(),
                SubjectKind = followUp.Subject.Kind,
                State = followUp.State.ToString(),
                NextDueUtc = followUp.IsOpen ? followUp.GetNextStep()?.DueUtc : null,
                CreatedUtc = followUp.CreatedUtc,
                Sequence = followUp.Sequence,
                ModifiedUtc = followUp.ModifiedUtc ?? followUp.CreatedUtc,
            });
    }
}
