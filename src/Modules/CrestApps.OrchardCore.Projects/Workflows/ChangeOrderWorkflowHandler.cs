using CrestApps.Core.Handlers;
using CrestApps.Core.Models;
using CrestApps.OrchardCore.Projects.Models;

namespace CrestApps.OrchardCore.Projects.Workflows;

/// <summary>
/// Starts <see cref="ChangeOrderChangedEvent"/> after a change order is saved or removed.
/// </summary>
internal sealed class ChangeOrderWorkflowHandler : CatalogEntryHandlerBase<ChangeOrder>
{
    public override Task CreatedAsync(CreatedContext<ChangeOrder> context, CancellationToken cancellationToken = default)
        => ProjectBudgetWorkflowInput.Changed(context.Model, "Created");

    public override Task UpdatedAsync(UpdatedContext<ChangeOrder> context, CancellationToken cancellationToken = default)
        => ProjectBudgetWorkflowInput.Changed(context.Model, "Updated");

    public override Task DeletedAsync(DeletedContext<ChangeOrder> context, CancellationToken cancellationToken = default)
        => ProjectBudgetWorkflowInput.Changed(context.Model, "Deleted");
}
