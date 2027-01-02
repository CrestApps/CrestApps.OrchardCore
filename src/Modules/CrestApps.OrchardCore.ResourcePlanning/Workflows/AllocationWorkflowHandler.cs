using CrestApps.Core.Handlers;
using CrestApps.Core.Models;
using CrestApps.OrchardCore.ResourcePlanning.Models;

namespace CrestApps.OrchardCore.ResourcePlanning.Workflows;

/// <summary>
/// Starts <see cref="AllocationDeletedEvent"/> after an allocation is deleted, whoever deleted it.
/// </summary>
internal sealed class AllocationWorkflowHandler : CatalogEntryHandlerBase<Allocation>
{
    public override Task DeletedAsync(DeletedContext<Allocation> context, CancellationToken cancellationToken = default)
    {
        ResourcePlanningWorkflowTrigger.Trigger(nameof(AllocationDeletedEvent), AllocationWorkflowInput.Of(context.Model), context.Model.ItemId);

        return Task.CompletedTask;
    }
}
