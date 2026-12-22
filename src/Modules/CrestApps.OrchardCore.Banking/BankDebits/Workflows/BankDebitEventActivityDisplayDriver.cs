using OrchardCore.Workflows.Display;

namespace CrestApps.OrchardCore.Banking.BankDebits.Workflows;

/// <summary>
/// Shows an event about a bank debit in the workflow editor.
/// </summary>
/// <typeparam name="TActivity">The event.</typeparam>
public sealed class BankDebitEventActivityDisplayDriver<TActivity> : ActivityDisplayDriver<TActivity>
    where TActivity : BankDebitEventActivity
{
}
