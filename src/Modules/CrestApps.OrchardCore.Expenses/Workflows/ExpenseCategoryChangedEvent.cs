using Microsoft.Extensions.Localization;

namespace CrestApps.OrchardCore.Expenses.Workflows;

/// <summary>Starts when an expense category is added, changed or removed.</summary>
public sealed class ExpenseCategoryChangedEvent(IStringLocalizer<ExpenseCategoryChangedEvent> stringLocalizer) : ExpensesEventActivity(stringLocalizer)
{
    /// <inheritdoc/>
    public override string Name => nameof(ExpenseCategoryChangedEvent);

    /// <inheritdoc/>
    public override LocalizedString DisplayText => S["Expense Category Changed"];
}
