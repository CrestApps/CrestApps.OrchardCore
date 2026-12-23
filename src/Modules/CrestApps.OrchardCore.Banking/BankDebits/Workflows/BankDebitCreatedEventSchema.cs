namespace CrestApps.OrchardCore.Banking.BankDebits.Workflows;

/// <summary>
/// Describes the Bank Debit Created event to CrestApps Recipes.
/// </summary>
internal sealed class BankDebitCreatedEventSchema : BankDebitEventSchemaBase
{
    /// <inheritdoc />
    public override string Name => nameof(BankDebitCreatedEvent);

    /// <inheritdoc />
    protected override string DisplayText => "Bank Debit Created";

    /// <inheritdoc />
    protected override string Description => "Starts when a debit of a bank account is asked for, before it goes to the bank." + DebitInput;
}
