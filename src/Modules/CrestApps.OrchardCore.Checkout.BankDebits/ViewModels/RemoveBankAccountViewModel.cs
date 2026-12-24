using CrestApps.OrchardCore.Parties.Models;

namespace CrestApps.OrchardCore.Checkout.BankDebits.ViewModels;

/// <summary>
/// The page that asks before a bank account is removed.
/// </summary>
public class RemoveBankAccountViewModel
{
    /// <summary>
    /// Gets or sets the ID of the bank account.
    /// </summary>
    public string AccountId { get; set; }

    /// <summary>
    /// Gets or sets the name of the account and its last digits.
    /// </summary>
    public string AccountName { get; set; }

    /// <summary>
    /// Gets or sets a value indicating whether the account is closed, and does not only stop paying.
    /// </summary>
    public bool IsClosed { get; set; }

    /// <summary>
    /// Gets or sets the party.
    /// </summary>
    public PartyRef Party { get; set; }

    /// <summary>
    /// Gets or sets the party's name.
    /// </summary>
    public string PartyName { get; set; }
}
