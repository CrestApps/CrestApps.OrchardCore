using CrestApps.Core.Handlers;
using CrestApps.Core.Models;
using CrestApps.OrchardCore.Approvals.Models;
using Microsoft.Extensions.DependencyInjection;
using OrchardCore.Environment.Shell.Scope;
using OrchardCore.Workflows.Services;

namespace CrestApps.OrchardCore.Approvals.Workflows;

/// <summary>
/// Starts the delegation workflow events when a delegation is added or removed, after the work commits.
/// </summary>
public sealed class ApprovalDelegationWorkflowHandler : CatalogEntryHandlerBase<ApprovalDelegation>
{
    /// <inheritdoc />
    public override Task CreatedAsync(CreatedContext<ApprovalDelegation> context, CancellationToken cancellationToken = default)
        => TriggerAsync(nameof(ApprovalDelegationCreatedEvent), context.Model);

    /// <inheritdoc />
    public override Task DeletedAsync(DeletedContext<ApprovalDelegation> context, CancellationToken cancellationToken = default)
        => TriggerAsync(nameof(ApprovalDelegationRemovedEvent), context.Model);

    private static Task TriggerAsync(string name, ApprovalDelegation delegation)
    {
        var input = ApprovalDelegationEventActivity.Input(delegation);

        ShellScope.AddDeferredTask(scope => scope.ServiceProvider.GetRequiredService<IWorkflowManager>().TriggerEventAsync(name, input, delegation.ItemId));

        return Task.CompletedTask;
    }
}
