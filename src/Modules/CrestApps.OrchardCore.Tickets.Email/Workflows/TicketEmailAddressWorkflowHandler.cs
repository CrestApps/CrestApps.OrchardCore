using CrestApps.Core.Handlers;
using CrestApps.Core.Models;
using CrestApps.OrchardCore.Tickets.Email.Models;
using Microsoft.Extensions.DependencyInjection;
using OrchardCore.Environment.Shell.Scope;
using OrchardCore.Workflows.Services;

namespace CrestApps.OrchardCore.Tickets.Email.Workflows;

/// <summary>
/// Starts <see cref="TicketEmailAddressChangedEvent"/> after a mapping is saved or removed.
/// </summary>
internal sealed class TicketEmailAddressWorkflowHandler : CatalogEntryHandlerBase<TicketEmailAddress>
{
    public override Task CreatedAsync(CreatedContext<TicketEmailAddress> context, CancellationToken cancellationToken = default)
        => TriggerAsync(context.Model, "Created");

    public override Task UpdatedAsync(UpdatedContext<TicketEmailAddress> context, CancellationToken cancellationToken = default)
        => TriggerAsync(context.Model, "Updated");

    public override Task DeletedAsync(DeletedContext<TicketEmailAddress> context, CancellationToken cancellationToken = default)
        => TriggerAsync(context.Model, "Deleted");

    private static Task TriggerAsync(TicketEmailAddress mapping, string change)
    {
        var input = new Dictionary<string, object>
        {
            ["MappingId"] = mapping.ItemId,
            ["Name"] = mapping.Name,
            ["AddressId"] = mapping.AddressId,
            ["DeskId"] = mapping.DeskId,
            ["Enabled"] = mapping.Enabled,
            ["Change"] = change,
        };

        ShellScope.AddDeferredTask(scope => scope.ServiceProvider.GetRequiredService<IWorkflowManager>().TriggerEventAsync(TicketsEmailConstants.Events.AddressChanged, input, mapping.ItemId));

        return Task.CompletedTask;
    }
}
