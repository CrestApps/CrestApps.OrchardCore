namespace CrestApps.OrchardCore.PaymentAuthorizations.Models;

/// <summary>
/// Who owns a bank account.
/// </summary>
public enum BankAccountHolderType
{
    /// <summary>
    /// A person, for personal, family or household purposes.
    /// </summary>
    Consumer = 0,

    /// <summary>
    /// A business.
    /// </summary>
    Business = 1,
}
