using CrestApps.Core.Handlers;
using CrestApps.Core.Models;
using CrestApps.OrchardCore.Integrations.Rmm.Models;

namespace CrestApps.OrchardCore.Integrations.Rmm.Workflows;

/// <summary>
/// Starts <see cref="RmmConnectionChangedEvent"/> when a connection is added, changed or removed.
/// </summary>
internal sealed class RmmConnectionWorkflowHandler : CatalogEntryHandlerBase<RmmConnection>
{
    public override Task CreatedAsync(CreatedContext<RmmConnection> context, CancellationToken cancellationToken = default)
        => Trigger(context.Model, "Created");

    public override Task UpdatedAsync(UpdatedContext<RmmConnection> context, CancellationToken cancellationToken = default)
        => Trigger(context.Model, "Updated");

    public override Task DeletedAsync(DeletedContext<RmmConnection> context, CancellationToken cancellationToken = default)
        => Trigger(context.Model, "Deleted");

    private static Task Trigger(RmmConnection connection, string change)
    {
        RmmWorkflowTrigger.Trigger(nameof(RmmConnectionChangedEvent), new Dictionary<string, object>
        {
            ["ConnectionId"] = connection.ItemId,
            ["Name"] = connection.Name,
            ["Provider"] = connection.Provider,
            ["Enabled"] = connection.Enabled,
            ["Change"] = change,
        }, connection.ItemId);

        return Task.CompletedTask;
    }
}
