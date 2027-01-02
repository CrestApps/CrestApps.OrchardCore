using Microsoft.Extensions.Localization;

namespace CrestApps.OrchardCore.Expenses.Workflows;

/// <summary>Starts when an expense policy is added, changed or removed.</summary>
public sealed class ExpensePolicyChangedEvent(IStringLocalizer<ExpensePolicyChangedEvent> stringLocalizer) : ExpensesEventActivity(stringLocalizer)
{
    /// <inheritdoc/>
    public override string Name => nameof(ExpensePolicyChangedEvent);

    /// <inheritdoc/>
    public override LocalizedString DisplayText => S["Expense Policy Changed"];
}
