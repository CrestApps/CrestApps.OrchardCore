namespace CrestApps.OrchardCore.Banking.BankDebits.Workflows;

/// <summary>
/// Describes the Bank Debit Returned event to CrestApps Recipes.
/// </summary>
internal sealed class BankDebitReturnedEventSchema : BankDebitEventSchemaBase
{
    /// <inheritdoc />
    public override string Name => nameof(BankDebitReturnedEvent);

    /// <inheritdoc />
    protected override string DisplayText => "Bank Debit Returned";

    /// <inheritdoc />
    protected override string Description => "Starts when a debit ended without the money. One the bank returned for missing funds starts it only when it is not presented again." + DebitInput;
}
