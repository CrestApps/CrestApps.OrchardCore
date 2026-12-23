namespace CrestApps.OrchardCore.Banking.BankDebits.Workflows;

/// <summary>
/// Describes the Bank Debit Cleared event to CrestApps Recipes.
/// </summary>
internal sealed class BankDebitClearedEventSchema : BankDebitEventSchemaBase
{
    /// <inheritdoc />
    public override string Name => nameof(BankDebitClearedEvent);

    /// <inheritdoc />
    protected override string DisplayText => "Bank Debit Cleared";

    /// <inheritdoc />
    protected override string Description => "Starts when the clearing time of a debit ended without a return, so it counts as paid." + DebitInput;
}
