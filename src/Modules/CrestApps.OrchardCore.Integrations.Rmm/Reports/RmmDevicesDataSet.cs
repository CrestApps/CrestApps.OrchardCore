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
