using System.Linq.Expressions;
using CrestApps.OrchardCore.OutboundRules.Core.Indexes;
using CrestApps.OrchardCore.OutboundRules.Core.Models;
using CrestApps.OrchardCore.OutboundRules.Core.Services;
using CrestApps.OrchardCore.OutboundRules.Models;
using CrestApps.OrchardCore.OutboundRules.Services;
using CrestApps.OrchardCore.Reports.DataSources;
using CrestApps.OrchardCore.Reports.Designer.DataSources;
using Microsoft.AspNetCore.Authorization;
using Microsoft.Extensions.Localization;
using OrchardCore.DataSources;
using ISession = YesSql.ISession;

namespace CrestApps.OrchardCore.OutboundRules.Reports;

/// <summary>
/// The <c>OutboundDecisions</c> data set: one row per contact the calling rules allowed or refused, with what was
/// decided, why, and what happened then. It backs reports such as how many contacts each rule held back, and how many
/// of them a source asked for. Only principals allowed to see the decisions read it.
/// </summary>
public sealed class OutboundDecisionsReportDataSet : IndexedReportDataSet<OutboundDecisionRecord, OutboundDecisionIndex>
{
    /// <summary>
    /// Initializes a new instance of the <see cref="OutboundDecisionsReportDataSet"/> class.
    /// </summary>
    /// <param name="session">The YesSql session the decisions are read from.</param>
    /// <param name="authorizationService">The authorization service.</param>
    /// <param name="names">Names sources, families and places.</param>
    /// <param name="describer">Says a reason in words.</param>
    /// <param name="stringLocalizer">The string localizer.</param>
    public OutboundDecisionsReportDataSet(
        ISession session,
        IAuthorizationService authorizationService,
        OutboundRuleNames names,
        IOutboundDecisionDescriber describer,
        IStringLocalizer<OutboundDecisionsReportDataSet> stringLocalizer)
        : base(
            new DataSetDescriptor(
                OutboundRulesReportDataSets.Decisions,
                stringLocalizer["Outbound decisions"],
                stringLocalizer["One row per call or text the calling rules allowed or refused: what was decided, why, and what happened then."]),
            session,
            authorizationService,
            OutboundRulesConstants.CollectionName,
            OutboundRulesPermissions.ViewOutboundDecisions)
    {
        var S = stringLocalizer;
        var contact = S["Contact"].Value;
        var decision = S["Decision"].Value;
        var outcome = S["What happened"].Value;

        AddField(OutboundRulesReportDataSets.DecisionIdField, S["Decision ID"], DataFieldType.Text, record => record.ItemId, decision).Identifier();
        AddField(OutboundRulesReportDataSets.CreatedUtcField, S["Decided"], DataFieldType.DateTime, record => record.CreatedUtc, decision);
        AddField(nameof(OutboundContactRequest.SourceKey), S["Source key"], DataFieldType.Text, record => record.Request.SourceKey, contact);
        AddField("SourceName", S["Source"], DataFieldType.Text, record => names.DescribeSource(record.Request.SourceKey), contact);
        AddField(nameof(OutboundContactRequest.Channel), S["Channel"], DataFieldType.Text, record => record.Request.Channel, contact);
        AddField(nameof(OutboundContactRequest.Purpose), S["Purpose"], DataFieldType.Text, record => record.Request.Purpose, contact);
        AddField("PhoneNumber", S["Phone number"], DataFieldType.Text, record => record.Request.Destination.Value, contact);
        AddField(nameof(OutboundContactRequest.CampaignId), S["Campaign ID"], DataFieldType.Text, record => record.Request.CampaignId, contact).Identifier();
        AddField(nameof(OutboundContactRequest.SubjectKind), S["Record kind"], DataFieldType.Text, record => record.Request.SubjectKind, contact);
        AddField(nameof(OutboundContactRequest.SubjectId), S["Record ID"], DataFieldType.Text, record => record.Request.SubjectId, contact).Identifier();
        AddField("OutcomeName", S["Outcome"], DataFieldType.Text, record => record.Outcome, decision);
        AddField("Family", S["Kind of rule"], DataFieldType.Text, record => Describe(DecidingResult(record)?.Family, names.DescribeFamily), decision);
        AddField("Place", S["Place of the rule"], DataFieldType.Text, record => Describe(DecidingResult(record)?.Jurisdiction, names.DescribePlace), decision);
        AddField(nameof(OutboundDecisionRecord.ReasonCode), S["Reason code"], DataFieldType.Text, record => record.ReasonCode, decision);
        AddField("Reason", S["Reason"], DataFieldType.Text, record => record.Outcome == OutboundOutcome.Allowed ? null : describer.DescribeReason(record.ReasonCode), decision);
        AddField(nameof(OutboundDecisionRecord.RuleId), S["Rule ID"], DataFieldType.Text, record => record.RuleId, decision);
        AddField(nameof(OutboundDecisionRecord.RuleSetVersion), S["Version of the rules"], DataFieldType.Text, record => record.RuleSetVersion, decision);
        AddField(nameof(OutboundDecisionRecord.NotBeforeUtc), S["Possible from"], DataFieldType.DateTime, record => record.NotBeforeUtc, decision);
        AddField("RecordedOnly", S["Against it, but only recorded"], DataFieldType.Integer, record => record.Results.Count(result => result.Outcome != OutboundOutcome.Allowed && !result.Enforced), decision);
        AddField("AttemptStateName", S["Attempt"], DataFieldType.Text, record => record.AttemptState, outcome);
        AddField(nameof(OutboundDecisionRecord.AttemptedUtc), S["Attempted"], DataFieldType.DateTime, record => record.AttemptedUtc, outcome);
        AddField(nameof(OutboundDecisionIndex.HasOverride), S["Refusal set aside"], DataFieldType.Boolean, record => record.Overrides.Length > 0, outcome);
        AddField(nameof(OutboundDecisionIndex.HasMissedObligation), S["Missed a duty"], DataFieldType.Boolean, record => record.MissedObligations.Length > 0, outcome);
        AddField(nameof(OutboundDecisionRecord.MissedObligations), S["Missed duties"], DataFieldType.Text, record => record.MissedObligations.Length == 0 ? null : string.Join("; ", record.MissedObligations.Select(kind => names.DescribeObligation(kind))), outcome);

        CompleteDescription();
    }

    /// <inheritdoc/>
    protected override (string Field, Expression<Func<OutboundDecisionIndex, DateTime>> Column)? DateColumn
        => (OutboundRulesReportDataSets.CreatedUtcField, index => index.CreatedUtc);

    /// <inheritdoc/>
    protected override IReadOnlyDictionary<string, Expression<Func<OutboundDecisionIndex, string>>> KeyColumns =>
        new Dictionary<string, Expression<Func<OutboundDecisionIndex, string>>>(StringComparer.Ordinal)
        {
            [OutboundRulesReportDataSets.DecisionIdField] = index => index.ItemId,
            [nameof(OutboundContactRequest.CampaignId)] = index => index.CampaignId,
            [nameof(OutboundContactRequest.SubjectId)] = index => index.SubjectId,
        };

    private static OutboundRuleResult DecidingResult(OutboundDecisionRecord record)
        => record.ToDecision().DecidingResult;

    private static string Describe(string value, Func<string, string> describe)
        => string.IsNullOrEmpty(value) ? null : describe(value);
}
