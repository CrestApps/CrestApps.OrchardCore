using CrestApps.OrchardCore.Integrations.Rmm.Models;
using CrestApps.OrchardCore.Integrations.Rmm.Services;

namespace CrestApps.OrchardCore.Integrations.Rmm.Workflows;

/// <summary>
/// Starts the alert and sync events once each change is saved.
/// </summary>
internal sealed class RmmWorkflowObserver : IRmmObserver
{
    public Task AlertRaisedAsync(RmmAlert alert, CancellationToken cancellationToken = default)
    {
        RmmWorkflowTrigger.Trigger(nameof(RmmAlertRaisedEvent), RmmWorkflowTrigger.Of(alert), alert.TicketId);

        return Task.CompletedTask;
    }

    public Task AlertClearedAsync(RmmAlert alert, CancellationToken cancellationToken = default)
    {
        RmmWorkflowTrigger.Trigger(nameof(RmmAlertClearedEvent), RmmWorkflowTrigger.Of(alert), alert.TicketId);

        return Task.CompletedTask;
    }

    public Task DevicesSyncedAsync(RmmConnection connection, RmmSyncResult result, CancellationToken cancellationToken = default)
    {
        RmmWorkflowTrigger.Trigger(nameof(RmmDevicesSyncedEvent), new Dictionary<string, object>
        {
            ["ConnectionId"] = connection.ItemId,
            ["Name"] = connection.Name,
            ["Devices"] = result.Devices.Count,
            ["Unmapped"] = result.Unmapped,
            ["Error"] = result.Error,
        }, connection.ItemId);

        return Task.CompletedTask;
    }
}
