using System.Linq.Expressions;
using CrestApps.OrchardCore.Integrations.Rmm.Core.Indexes;
using CrestApps.OrchardCore.Integrations.Rmm.Models;
using CrestApps.OrchardCore.Reports.DataSources;
using CrestApps.OrchardCore.Reports.Designer.DataSources;
using Microsoft.AspNetCore.Authorization;
using Microsoft.Extensions.Localization;
using OrchardCore.DataSources;
using OrchardCore.Localization;
using ISession = YesSql.ISession;

namespace CrestApps.OrchardCore.Integrations.Rmm.Reports;

/// <summary>
/// A data set of the RMM data source.
/// </summary>
public interface IRmmReportDataSet : IRecordDataSet
{
}

/// <summary>
/// The RMM data source, for reports and data pipelines: the alerts the tools raised (and the tickets they opened), and
/// the devices synced. It needs <see cref="RmmPermissions.ManageIntegrations"/>.
/// </summary>
public sealed class RmmReportDataSource : RecordDataSource, IDataSource
{
    private readonly IRmmReportDataSet[] _dataSets;

    /// <summary>
    /// Initializes a new instance of the <see cref="RmmReportDataSource"/> class.
    /// </summary>
    /// <param name="dataSets">The data sets.</param>
    public RmmReportDataSource(IEnumerable<IRmmReportDataSet> dataSets)
    {
        _dataSets = dataSets.ToArray();
    }

    /// <summary>Gets the name of the data source.</summary>
    public static string Name => "Rmm";

    /// <summary>Gets the name people see.</summary>
    public static LocalizationSource DisplayName { get; } = LocalizationSource.Create<RmmReportDataSource>("RMM");

    /// <summary>Gets what the data source holds.</summary>
    public static LocalizationSource Description { get; } = LocalizationSource.Create<RmmReportDataSource>("The alerts RMM tools raised with the tickets they opened, and the devices synced from them, by account.");

    /// <inheritdoc/>
    protected override IEnumerable<IRecordDataSet> DataSets => _dataSets;
}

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

/// <summary>
/// One row per device synced from an RMM tool: connection, account, name, kind, serial number, make and model,
/// operating system, when it last reported and was synced, and whether the tool still lists it.
/// </summary>
public sealed class RmmDevicesDataSet : IndexedReportDataSet<RmmDevice, RmmDeviceIndex>, IRmmReportDataSet
{
    /// <summary>The name of the data set.</summary>
    public const string DataSetName = "RmmDevices";

    /// <summary>
    /// Initializes a new instance of the <see cref="RmmDevicesDataSet"/> class.
    /// </summary>
    public RmmDevicesDataSet(ISession session, IAuthorizationService authorizationService, IStringLocalizer<RmmDevicesDataSet> stringLocalizer)
        : base(
            new DataSetDescriptor(DataSetName, stringLocalizer["RMM devices"], stringLocalizer["One row per device synced from an RMM tool: its connection, account, name, kind, serial number, manufacturer and model, operating system, when it last reported and was synced, and whether the tool still lists it."]),
            session,
            authorizationService,
            RmmConstants.CollectionName,
            RmmPermissions.ManageIntegrations)
    {
        var S = stringLocalizer;
        var device = S["RMM device"].Value;

        AddField("DeviceId", S["Device ID"], DataFieldType.Text, row => row.ItemId, device).Identifier();
        AddField(nameof(RmmDevice.ConnectionId), S["Connection ID"], DataFieldType.Text, row => row.ConnectionId, device).Identifier();
        AddField(nameof(RmmDevice.AccountId), S["Account ID"], DataFieldType.Text, row => row.AccountId, device).Identifier();
        AddField(nameof(RmmDevice.ExternalId), S["ID in the tool"], DataFieldType.Text, row => row.ExternalId, device);
        AddField(nameof(RmmDevice.Name), S["Name"], DataFieldType.Text, row => row.Name, device);
        AddField(nameof(RmmDevice.DeviceClass), S["Kind"], DataFieldType.Text, row => row.DeviceClass, device);
        AddField(nameof(RmmDevice.SerialNumber), S["Serial number"], DataFieldType.Text, row => row.SerialNumber, device);
        AddField(nameof(RmmDevice.Manufacturer), S["Manufacturer"], DataFieldType.Text, row => row.Manufacturer, device);
        AddField(nameof(RmmDevice.Model), S["Model"], DataFieldType.Text, row => row.Model, device);
        AddField(nameof(RmmDevice.OperatingSystem), S["Operating system"], DataFieldType.Text, row => row.OperatingSystem, device);
        AddField("Mapped", S["Mapped"], DataFieldType.Boolean, row => !string.IsNullOrEmpty(row.AccountId), device);
        AddField(nameof(RmmDevice.Active), S["Listed by the tool"], DataFieldType.Boolean, row => row.Active, device);
        AddField(nameof(RmmDevice.LastContactUtc), S["Last reported"], DataFieldType.DateTime, row => row.LastContactUtc, device);
        AddField(nameof(RmmDevice.SyncedUtc), S["Synced"], DataFieldType.DateTime, row => row.SyncedUtc, device);

        CompleteDescription();
    }

    /// <inheritdoc/>
    protected override (string Field, Expression<Func<RmmDeviceIndex, DateTime>> Column)? DateColumn
        => (nameof(RmmDevice.SyncedUtc), index => index.SyncedUtc);

    /// <inheritdoc/>
    protected override IReadOnlyDictionary<string, Expression<Func<RmmDeviceIndex, string>>> KeyColumns =>
        new Dictionary<string, Expression<Func<RmmDeviceIndex, string>>>(StringComparer.Ordinal)
        {
            ["DeviceId"] = index => index.ItemId,
            [nameof(RmmDevice.ConnectionId)] = index => index.ConnectionId,
            [nameof(RmmDevice.AccountId)] = index => index.AccountId,
        };
}
