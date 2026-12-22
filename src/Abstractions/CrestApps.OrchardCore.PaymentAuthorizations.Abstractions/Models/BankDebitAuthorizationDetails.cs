namespace CrestApps.OrchardCore.PaymentAuthorizations.Models;

/// <summary>
/// What a bank debit needs besides the scope, kept on an authorization of the
/// <see cref="PaymentAuthorizationsConstants.Rails.BankDebit"/> rail.
/// </summary>
public sealed class BankDebitAuthorizationDetails
{
    /// <summary>
    /// Gets or sets whether a business or a consumer owns the bank account.
    /// </summary>
    public BankAccountHolderType HolderType { get; set; }

    /// <summary>
    /// Gets or sets the standard entry class code the debits are sent with, such as <c>CCD</c>, <c>PPD</c> or <c>WEB</c>.
    /// </summary>
    public string StandardEntryClass { get; set; }
}
