namespace CrestApps.OrchardCore.Banking.BankDebits.Workflows;

/// <summary>
/// Describes the Bank Debit Transmitted event to CrestApps Recipes.
/// </summary>
internal sealed class BankDebitTransmittedEventSchema : BankDebitEventSchemaBase
{
    /// <inheritdoc />
    public override string Name => nameof(BankDebitTransmittedEvent);

    /// <inheritdoc />
    protected override string DisplayText => "Bank Debit Transmitted";

    /// <inheritdoc />
    protected override string Description => "Starts when the bank file of a debit was sent to the bank." + DebitInput;
}
