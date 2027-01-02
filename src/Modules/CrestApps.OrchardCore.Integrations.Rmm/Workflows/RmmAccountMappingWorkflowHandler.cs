using CrestApps.Core.Handlers;
using CrestApps.Core.Models;
using CrestApps.OrchardCore.Integrations.Rmm.Models;

namespace CrestApps.OrchardCore.Integrations.Rmm.Workflows;

/// <summary>
/// Starts <see cref="RmmAccountMappingChangedEvent"/> when a mapping is added, changed or removed.
/// </summary>
internal sealed class RmmAccountMappingWorkflowHandler : CatalogEntryHandlerBase<RmmAccountMapping>
{
    public override Task CreatedAsync(CreatedContext<RmmAccountMapping> context, CancellationToken cancellationToken = default)
        => Trigger(context.Model, "Created");

    public override Task UpdatedAsync(UpdatedContext<RmmAccountMapping> context, CancellationToken cancellationToken = default)
        => Trigger(context.Model, "Updated");

    public override Task DeletedAsync(DeletedContext<RmmAccountMapping> context, CancellationToken cancellationToken = default)
        => Trigger(context.Model, "Deleted");

    private static Task Trigger(RmmAccountMapping mapping, string change)
    {
        RmmWorkflowTrigger.Trigger(nameof(RmmAccountMappingChangedEvent), new Dictionary<string, object>
        {
            ["MappingId"] = mapping.ItemId,
            ["ConnectionId"] = mapping.ConnectionId,
            ["Organization"] = mapping.ExternalOrganizationId,
            ["AccountId"] = mapping.AccountId,
            ["DeskId"] = mapping.DeskId,
            ["Change"] = change,
        }, mapping.ItemId);

        return Task.CompletedTask;
    }
}
