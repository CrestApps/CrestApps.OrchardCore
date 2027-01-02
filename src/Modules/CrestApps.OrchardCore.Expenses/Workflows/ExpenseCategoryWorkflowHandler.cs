using CrestApps.Core.Handlers;
using CrestApps.Core.Models;
using CrestApps.OrchardCore.Expenses.Models;

namespace CrestApps.OrchardCore.Expenses.Workflows;

/// <summary>
/// Starts <see cref="ExpenseCategoryChangedEvent"/> when a category is added, changed or removed.
/// </summary>
internal sealed class ExpenseCategoryWorkflowHandler : CatalogEntryHandlerBase<ExpenseCategory>
{
    public override Task CreatedAsync(CreatedContext<ExpenseCategory> context, CancellationToken cancellationToken = default)
        => Trigger(context.Model, "Created");

    public override Task UpdatedAsync(UpdatedContext<ExpenseCategory> context, CancellationToken cancellationToken = default)
        => Trigger(context.Model, "Updated");

    public override Task DeletedAsync(DeletedContext<ExpenseCategory> context, CancellationToken cancellationToken = default)
        => Trigger(context.Model, "Deleted");

    private static Task Trigger(ExpenseCategory category, string change)
    {
        ExpensesWorkflowTrigger.Trigger(nameof(ExpenseCategoryChangedEvent), new Dictionary<string, object>
        {
            ["CategoryId"] = category.ItemId,
            ["Name"] = category.Name,
            ["Kind"] = category.Kind.ToString(),
            ["Enabled"] = category.Enabled,
            ["Change"] = change,
        }, category.ItemId);

        return Task.CompletedTask;
    }
}
