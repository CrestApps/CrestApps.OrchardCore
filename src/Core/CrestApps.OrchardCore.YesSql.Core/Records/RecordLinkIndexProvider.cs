using CrestApps.OrchardCore.Records;
using YesSql.Indexes;

namespace CrestApps.OrchardCore.YesSql.Core.Records;

/// <summary>
/// Maps each record link to its <see cref="RecordLinkIndex"/> row.
/// </summary>
public sealed class RecordLinkIndexProvider : IndexProvider<RecordLink>
{
    /// <summary>
    /// Initializes a new instance of the <see cref="RecordLinkIndexProvider"/> class.
    /// </summary>
    public RecordLinkIndexProvider()
    {
        CollectionName = RecordLinkConstants.CollectionName;
    }

    /// <inheritdoc/>
    public override void Describe(DescribeContext<RecordLink> context)
        => context.For<RecordLinkIndex>()
            .ExclusiveToDocumentType()
            .SingleRecordPerDocument()
            .Map(link => new RecordLinkIndex
            {
                ItemId = link.ItemId,
                FromKind = link.From.Kind,
                FromId = link.From.Id,
                ToKind = link.To.Kind,
                ToId = link.To.Id,
                Kind = link.Kind,
                CreatedUtc = link.CreatedUtc,
            });
}
