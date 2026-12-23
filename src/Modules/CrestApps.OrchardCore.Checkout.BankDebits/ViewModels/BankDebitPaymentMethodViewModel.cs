namespace CrestApps.OrchardCore.Checkout.BankDebits.ViewModels;

/// <summary>
/// The payment step's panel for paying from a bank account.
/// </summary>
public class BankDebitPaymentMethodViewModel
{
    /// <summary>
    /// Gets or sets a value indicating whether the person can pay from the bank accounts of the party that owes the money.
    /// </summary>
    public bool CanPay { get; set; }

    /// <summary>
    /// Gets or sets a value indicating whether the person is signed in.
    /// </summary>
    public bool IsSignedIn { get; set; }

    /// <summary>
    /// Gets or sets the bank accounts to choose from.
    /// </summary>
    public IReadOnlyList<BankPaymentOption> Accounts { get; set; } = [];

    /// <summary>
    /// Gets or sets where the payer adds and verifies bank accounts.
    /// </summary>
    public string ManageUrl { get; set; }
}
