using CrestApps.OrchardCore.Parties.Models;

namespace CrestApps.OrchardCore.Checkout.BankDebits.Models;

/// <summary>
/// Kept on a bank account its owner chose to pay from. An account without it, such as one a person is only paid into, is
/// never offered or charged.
/// </summary>
public sealed class BankPaymentAccount
{
    /// <summary>
    /// Gets or sets the party the account pays for. The account stops paying when its owner becomes someone else.
    /// </summary>
    public PartyRef Owner { get; set; }

    /// <summary>
    /// Gets or sets the ID of the user who chose the account.
    /// </summary>
    public string AddedById { get; set; }

    /// <summary>
    /// Gets or sets a value indicating whether the account was added to pay from. Such an account is closed when it is
    /// removed; another one only stops paying.
    /// </summary>
    public bool WasAddedToPay { get; set; }
}
