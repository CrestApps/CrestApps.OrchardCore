using CrestApps.OrchardCore.OutboundRules.Core.Models;
using YesSql.Indexes;

namespace CrestApps.OrchardCore.OutboundRules.Core.Indexes;

/// <summary>
/// Maps the kept rules to their index.
/// </summary>
public sealed class OutboundRuleSetIndexProvider : IndexProvider<OutboundRuleSetSnapshot>
{
    /// <summary>
    /// Initializes a new instance of the <see cref="OutboundRuleSetIndexProvider"/> class.
    /// </summary>
    public OutboundRuleSetIndexProvider()
    {
        CollectionName = OutboundRulesConstants.CollectionName;
    }

    /// <inheritdoc/>
    public override void Describe(DescribeContext<OutboundRuleSetSnapshot> context)
    {
        context
            .For<OutboundRuleSetIndex>()
            .ExclusiveToDocumentType()
            .SingleRecordPerDocument()
            .Map(snapshot => new OutboundRuleSetIndex { Version = snapshot.Version });
    }
}
