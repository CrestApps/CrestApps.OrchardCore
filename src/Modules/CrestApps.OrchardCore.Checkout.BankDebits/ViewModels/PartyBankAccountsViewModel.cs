using CrestApps.OrchardCore.Parties.Models;

namespace CrestApps.OrchardCore.Checkout.BankDebits.ViewModels;

/// <summary>
/// The bank accounts of a party the signed-in person pays for.
/// </summary>
public class PartyBankAccountsViewModel
{
    /// <summary>
    /// Gets or sets the party.
    /// </summary>
    public PartyRef Party { get; set; }

    /// <summary>
    /// Gets or sets the party's name.
    /// </summary>
    public string PartyName { get; set; }

    /// <summary>
    /// Gets or sets the bank accounts.
    /// </summary>
    public IReadOnlyList<PartyBankAccountRow> Accounts { get; set; } = [];
}
