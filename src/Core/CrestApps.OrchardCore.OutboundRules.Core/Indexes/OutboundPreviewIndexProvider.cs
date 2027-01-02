using CrestApps.OrchardCore.OutboundRules.Core.Models;
using YesSql.Indexes;

namespace CrestApps.OrchardCore.OutboundRules.Core.Indexes;

/// <summary>
/// Maps each <see cref="OutboundPreview"/> to one <see cref="OutboundPreviewIndex"/> row.
/// </summary>
public sealed class OutboundPreviewIndexProvider : IndexProvider<OutboundPreview>
{
    /// <summary>
    /// Initializes a new instance of the <see cref="OutboundPreviewIndexProvider"/> class.
    /// </summary>
    public OutboundPreviewIndexProvider()
    {
        CollectionName = OutboundRulesConstants.CollectionName;
    }

    /// <inheritdoc/>
    public override void Describe(DescribeContext<OutboundPreview> context)
    {
        context
            .For<OutboundPreviewIndex>()
            .ExclusiveToDocumentType()
            .SingleRecordPerDocument()
            .Map(preview => new OutboundPreviewIndex
            {
                ItemId = preview.ItemId,
                SubjectKey = OutboundPreviewIndex.GetSubjectKey(preview.SourceKey, preview.SubjectId),
                CreatedUtc = preview.CreatedUtc,
            });
    }
}
