using CrestApps.OrchardCore.OutboundRules.Core.Models;
using YesSql.Indexes;

namespace CrestApps.OrchardCore.OutboundRules.Core.Indexes;

/// <summary>
/// Maps each <see cref="ReassignedNumberRecord"/> to one <see cref="ReassignedNumberIndex"/> row.
/// </summary>
public sealed class ReassignedNumberIndexProvider : IndexProvider<ReassignedNumberRecord>
{
    /// <summary>
    /// Initializes a new instance of the <see cref="ReassignedNumberIndexProvider"/> class.
    /// </summary>
    public ReassignedNumberIndexProvider()
    {
        CollectionName = OutboundRulesConstants.CollectionName;
    }

    /// <inheritdoc/>
    public override void Describe(DescribeContext<ReassignedNumberRecord> context)
    {
        context
            .For<ReassignedNumberIndex>()
            .ExclusiveToDocumentType()
            .SingleRecordPerDocument()
            .Map(record => new ReassignedNumberIndex
            {
                Number = record.Number,
                AskedUtc = record.AskedUtc,
            });
    }
}
