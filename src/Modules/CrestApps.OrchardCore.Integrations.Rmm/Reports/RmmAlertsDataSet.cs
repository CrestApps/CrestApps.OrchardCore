using System.Linq.Expressions;
using CrestApps.OrchardCore.Integrations.Rmm.Core.Indexes;
using CrestApps.OrchardCore.Integrations.Rmm.Models;
using CrestApps.OrchardCore.Reports.DataSources;
using CrestApps.OrchardCore.Reports.Designer.DataSources;
using Microsoft.AspNetCore.Authorization;
using Microsoft.Extensions.Localization;
using OrchardCore.DataSources;
using ISession = YesSql.ISession;

namespace CrestApps.OrchardCore.Integrations.Rmm.Reports;

/// <summary>
/// One row per RMM alert: connection, account, device, severity, when it was raised and cleared, how often it repeated,
/// its ticket and whether the ticket was solved when it cleared.
/// </summary>
public sealed class RmmAlertsDataSet : IndexedReportDataSet<RmmAlert, RmmAlertIndex>, IRmmReportDataSet
{
    /// <summary>The name of the data set.</summary>
    public const string DataSetName = "RmmAlerts";

    /// <summary>
    /// Initializes a new instance of the <see cref="RmmAlertsDataSet"/> class.
    /// </summary>
    public RmmAlertsDataSet(ISession session, IAuthorizationService authorizationService, IStringLocalizer<RmmAlertsDataSet> stringLocalizer)
        : base(
            new DataSetDescriptor(DataSetName, stringLocalizer["RMM alerts"], stringLocalizer["One row per alert an RMM tool raised: its connection, account, device, severity and title, when it was raised and cleared, how often it repeated while open, its ticket, and whether the ticket was solved when it cleared."]),
            session,
            authorizationService,
            RmmConstants.CollectionName,
            RmmPermissions.ManageIntegrations)
    {
        var S = stringLocalizer;
        var alert = S["RMM alert"].Value;

        AddField("AlertId", S["Alert ID"], DataFieldType.Text, row => row.ItemId, alert).Identifier();
        AddField(nameof(RmmAlert.ConnectionId), S["Connection ID"], DataFieldType.Text, row => row.ConnectionId, alert).Identifier();
        AddField(nameof(RmmAlert.AccountId), S["Account ID"], DataFieldType.Text, row => row.AccountId, alert).Identifier();
        AddField(nameof(RmmAlert.TicketId), S["Ticket ID"], DataFieldType.Text, row => row.TicketId, alert).Identifier();
        AddField(nameof(RmmAlert.AlertKey), S["Alert key"], DataFieldType.Text, row => row.AlertKey, alert);
        AddField(nameof(RmmAlert.Status), S["Status"], DataFieldType.Text, row => row.Status.ToString(), alert);
        AddField(nameof(RmmAlert.Severity), S["Severity"], DataFieldType.Text, row => row.Severity, alert);
        AddField(nameof(RmmAlert.Title), S["Title"], DataFieldType.Text, row => row.Title, alert);
        AddField(nameof(RmmAlert.DeviceName), S["Device"], DataFieldType.Text, row => row.DeviceName, alert);
        AddField(nameof(RmmAlert.Occurrences), S["Occurrences"], DataFieldType.Integer, row => (long)row.Occurrences, alert);
        AddField("Mapped", S["Mapped"], DataFieldType.Boolean, row => !string.IsNullOrEmpty(row.AccountId), alert);
        AddField(nameof(RmmAlert.Resolved), S["Ticket solved on clear"], DataFieldType.Boolean, row => row.Resolved, alert);
        AddField(nameof(RmmAlert.RaisedUtc), S["Raised"], DataFieldType.DateTime, row => row.RaisedUtc, alert);
        AddField(nameof(RmmAlert.ClearedUtc), S["Cleared"], DataFieldType.DateTime, row => row.ClearedUtc, alert);
        AddField("OpenMinutes", S["Minutes open"], DataFieldType.Decimal, row => row.ClearedUtc is { } cleared ? (decimal)Math.Round((cleared - row.RaisedUtc).TotalMinutes, 1) : null, alert);

        CompleteDescription();
    }

    /// <inheritdoc/>
    protected override (string Field, Expression<Func<RmmAlertIndex, DateTime>> Column)? DateColumn
        => (nameof(RmmAlert.RaisedUtc), index => index.RaisedUtc);

    /// <inheritdoc/>
    protected override IReadOnlyDictionary<string, Expression<Func<RmmAlertIndex, string>>> KeyColumns =>
        new Dictionary<string, Expression<Func<RmmAlertIndex, string>>>(StringComparer.Ordinal)
        {
            ["AlertId"] = index => index.ItemId,
            [nameof(RmmAlert.ConnectionId)] = index => index.ConnectionId,
            [nameof(RmmAlert.AccountId)] = index => index.AccountId,
            [nameof(RmmAlert.TicketId)] = index => index.TicketId,
        };

    /// <inheritdoc/>
    protected override void DescribeColumns(ReportIndexConditions<RmmAlertIndex> columns)
    {
        columns.Text(nameof(RmmAlert.Status), nameof(RmmAlertIndex.Status));
        columns.Text(nameof(RmmAlert.Severity), nameof(RmmAlertIndex.Severity));
    }
}
