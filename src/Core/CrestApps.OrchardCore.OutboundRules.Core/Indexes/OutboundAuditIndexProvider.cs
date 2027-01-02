using CrestApps.OrchardCore.OutboundRules.Core.Models;
using YesSql.Indexes;

namespace CrestApps.OrchardCore.OutboundRules.Core.Indexes;

/// <summary>
/// Maps the checks of past decisions to their index.
/// </summary>
public sealed class OutboundAuditIndexProvider : IndexProvider<OutboundAudit>
{
    /// <summary>
    /// Initializes a new instance of the <see cref="OutboundAuditIndexProvider"/> class.
    /// </summary>
    public OutboundAuditIndexProvider()
    {
        CollectionName = OutboundRulesConstants.CollectionName;
    }

    /// <inheritdoc/>
    public override void Describe(DescribeContext<OutboundAudit> context)
    {
        context
            .For<OutboundAuditIndex>()
            .ExclusiveToDocumentType()
            .SingleRecordPerDocument()
            .Map(audit => new OutboundAuditIndex
            {
                ItemId = audit.ItemId,
                CreatedUtc = audit.CreatedUtc,
            });
    }
}
