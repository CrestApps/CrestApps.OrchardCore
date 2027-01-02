using CrestApps.OrchardCore.OutboundRules.Core.Models;
using YesSql.Indexes;

namespace CrestApps.OrchardCore.OutboundRules.Core.Indexes;

/// <summary>
/// Maps each <see cref="OutboundDecisionRecord"/> to one <see cref="OutboundDecisionIndex"/> row.
/// </summary>
public sealed class OutboundDecisionIndexProvider : IndexProvider<OutboundDecisionRecord>
{
    /// <summary>
    /// Initializes a new instance of the <see cref="OutboundDecisionIndexProvider"/> class.
    /// </summary>
    public OutboundDecisionIndexProvider()
    {
        CollectionName = OutboundRulesConstants.CollectionName;
    }

    /// <inheritdoc/>
    public override void Describe(DescribeContext<OutboundDecisionRecord> context)
    {
        context
            .For<OutboundDecisionIndex>()
            .ExclusiveToDocumentType()
            .SingleRecordPerDocument()
            .Map(Map);
    }

    private static OutboundDecisionIndex Map(OutboundDecisionRecord record)
    {
        var wasAttempted = record.AttemptState is OutboundAttemptState.Unknown or OutboundAttemptState.Accepted;
        var isReserved = !wasAttempted && record.Permit is not null && record.Permit.UsedRoles.Count == 0;

        return new OutboundDecisionIndex
        {
            ItemId = record.ItemId,
            AttemptKey = record.AttemptKey,
            SourceKey = record.Request.SourceKey,
            Channel = record.Request.Channel,
            Destination = record.DestinationHash ?? record.Request.Destination.Value,
            Party = record.Request.Party?.ToString(),
            Purpose = record.Request.Purpose,
            Outcome = (int)record.Outcome,
            ReasonCode = record.ReasonCode,
            RuleId = record.RuleId,
            RuleSetVersion = record.RuleSetVersion,
            CampaignId = record.Request.CampaignId,
            SubjectKind = record.Request.SubjectKind,
            SubjectId = record.Request.SubjectId,
            AttemptState = (int)record.AttemptState,
            HasOverride = record.Overrides.Length > 0,
            HasMissedObligation = record.MissedObligations.Length > 0,
            CreatedUtc = record.CreatedUtc,
            CountedUtc = wasAttempted ? record.AttemptedUtc : isReserved ? record.Permit.IssuedUtc : null,
            CountedUntilUtc = isReserved ? record.Permit.ExpiresUtc : null,
        };
    }
}
