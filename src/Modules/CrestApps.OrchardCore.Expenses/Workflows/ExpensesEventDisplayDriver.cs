using OrchardCore.Workflows.Display;

namespace CrestApps.OrchardCore.Expenses.Workflows;

/// <summary>
/// Shows an Expenses event, which has no settings.
/// </summary>
/// <typeparam name="TActivity">The event.</typeparam>
public sealed class ExpensesEventDisplayDriver<TActivity> : ActivityDisplayDriver<TActivity>
    where TActivity : ExpensesEventActivity
{
}
