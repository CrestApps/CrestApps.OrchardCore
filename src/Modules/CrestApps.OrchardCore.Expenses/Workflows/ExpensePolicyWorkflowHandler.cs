using CrestApps.Core.Handlers;
using CrestApps.Core.Models;
using CrestApps.OrchardCore.Expenses.Models;

namespace CrestApps.OrchardCore.Expenses.Workflows;

/// <summary>
/// Starts <see cref="ExpensePolicyChangedEvent"/> when a policy is added, changed or removed.
/// </summary>
internal sealed class ExpensePolicyWorkflowHandler : CatalogEntryHandlerBase<ExpensePolicy>
{
    public override Task CreatedAsync(CreatedContext<ExpensePolicy> context, CancellationToken cancellationToken = default)
        => Trigger(context.Model, "Created");

    public override Task UpdatedAsync(UpdatedContext<ExpensePolicy> context, CancellationToken cancellationToken = default)
        => Trigger(context.Model, "Updated");

    public override Task DeletedAsync(DeletedContext<ExpensePolicy> context, CancellationToken cancellationToken = default)
        => Trigger(context.Model, "Deleted");

    private static Task Trigger(ExpensePolicy policy, string change)
    {
        ExpensesWorkflowTrigger.Trigger(nameof(ExpensePolicyChangedEvent), new Dictionary<string, object>
        {
            ["PolicyId"] = policy.ItemId,
            ["Name"] = policy.Name,
            ["CategoryId"] = policy.CategoryId,
            ["Enabled"] = policy.Enabled,
            ["Change"] = change,
        }, policy.ItemId);

        return Task.CompletedTask;
    }
}
