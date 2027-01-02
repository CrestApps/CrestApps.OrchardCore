using System.Linq.Expressions;
using CrestApps.OrchardCore.OutboundRules.Core.Indexes;
using CrestApps.OrchardCore.OutboundRules.Core.Models;
using CrestApps.OrchardCore.OutboundRules.Core.Services;
using CrestApps.OrchardCore.Reports;
using CrestApps.OrchardCore.Reports.DataSources;
using CrestApps.OrchardCore.Reports.Designer.DataSources;
using Microsoft.AspNetCore.Authorization;
using Microsoft.Extensions.Localization;
using OrchardCore.DataSources;
using YesSql;
using ISession = YesSql.ISession;

namespace CrestApps.OrchardCore.OutboundRules.Reports;

/// <summary>
/// The <c>OutboundOverrides</c> data set: one row each time a person set a refusal aside, with who it was, the reason
/// they gave, and whether the call was made then. Only principals allowed to see the decisions read it.
/// </summary>
public sealed class OutboundOverridesReportDataSet : IndexedReportDataSet<OutboundDecisionRecord, OutboundDecisionIndex, OutboundOverrideRow>
{
    /// <summary>
    /// Initializes a new instance of the <see cref="OutboundOverridesReportDataSet"/> class.
    /// </summary>
    /// <param name="session">The YesSql session the decisions are read from.</param>
    /// <param name="authorizationService">The authorization service.</param>
    /// <param name="names">Names where a contact came from.</param>
    /// <param name="stringLocalizer">The string localizer.</param>
    public OutboundOverridesReportDataSet(
        ISession session,
        IAuthorizationService authorizationService,
        OutboundRuleNames names,
        IStringLocalizer<OutboundOverridesReportDataSet> stringLocalizer)
        : base(
            new DataSetDescriptor(
                OutboundRulesReportDataSets.Overrides,
                stringLocalizer["Outbound overrides"],
                stringLocalizer["One row each time a person set a refusal of the calling rules aside: who, why, and whether the call was made then."]),
            session,
            authorizationService,
            OutboundRulesConstants.CollectionName,
            OutboundRulesPermissions.ViewOutboundDecisions)
    {
        var S = stringLocalizer;
        var who = S["Override"].Value;
        var decision = S["Decision"].Value;

        AddField(OutboundRulesReportDataSets.DecisionIdField, S["Decision ID"], DataFieldType.Text, row => row.Decision.ItemId, decision)
            .Identifier(new DataFieldReference(OutboundRulesReportDataSets.Source, OutboundRulesReportDataSets.Decisions, OutboundRulesReportDataSets.DecisionIdField));
        AddField(OutboundRulesReportDataSets.CreatedUtcField, S["Decided"], DataFieldType.DateTime, row => row.Decision.CreatedUtc, decision);
        AddField("SourceName", S["Source"], DataFieldType.Text, row => names.DescribeSource(row.Decision.Request.SourceKey), decision);
        AddField("PhoneNumber", S["Phone number"], DataFieldType.Text, row => row.Decision.Request.Destination.Value, decision);
        AddField(nameof(OutboundOverride.UserId), S["User ID"], DataFieldType.Text, row => row.Override.UserId, who)
            .Identifier(new DataFieldReference(ReportsConstants.UsersDataSource, ReportsConstants.UsersDataSet, ReportsConstants.UserIdField));
        AddField(nameof(OutboundOverride.UserName), S["User"], DataFieldType.Text, row => row.Override.UserName, who);
        AddField(nameof(OutboundOverride.RuleId), S["Rule ID"], DataFieldType.Text, row => row.Override.RuleId, who);
        AddField(nameof(OutboundOverride.Reason), S["Reason"], DataFieldType.Text, row => row.Override.Reason, who);
        AddField("SetAsideUtc", S["Set aside"], DataFieldType.DateTime, row => row.Override.CreatedUtc, who);
        AddField(nameof(OutboundOverride.UsedUtc), S["Used"], DataFieldType.DateTime, row => row.Override.UsedUtc, who);
        AddField("IsUsed", S["Was used"], DataFieldType.Boolean, row => row.Override.UsedUtc.HasValue, who);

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
        };

    /// <inheritdoc/>
    protected override Task<Func<IQueryIndex<OutboundDecisionIndex>, IQueryIndex<OutboundDecisionIndex>>> RestrictAsync(
        DataSourceContext context,
        CancellationToken cancellationToken)
        => Task.FromResult<Func<IQueryIndex<OutboundDecisionIndex>, IQueryIndex<OutboundDecisionIndex>>>(rows => rows.Where(index => index.HasOverride));

    /// <inheritdoc/>
    protected override IEnumerable<OutboundOverrideRow> GetRows(OutboundDecisionRecord document)
        => document.Overrides.Select(item => new OutboundOverrideRow(document, item));
}
