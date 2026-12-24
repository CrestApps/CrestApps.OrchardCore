using CrestApps.OrchardCore.Banking.Models;
using CrestApps.OrchardCore.Parties.Models;
using Microsoft.AspNetCore.Mvc.ModelBinding;

namespace CrestApps.OrchardCore.Checkout.BankDebits.ViewModels;

/// <summary>
/// The form that adds a bank account to pay from.
/// </summary>
public class AddBankAccountViewModel
{
    /// <summary>
    /// Gets or sets what the owner calls the account.
    /// </summary>
    public string Name { get; set; }

    /// <summary>
    /// Gets or sets the name of the account holder as the bank knows it.
    /// </summary>
    public string HolderName { get; set; }

    /// <summary>
    /// Gets or sets the kind of account.
    /// </summary>
    public BankAccountKind AccountKind { get; set; }

    /// <summary>
    /// Gets or sets the routing number.
    /// </summary>
    public string RoutingNumber { get; set; }

    /// <summary>
    /// Gets or sets the account number. It is never shown again.
    /// </summary>
    public string AccountNumber { get; set; }

    /// <summary>
    /// Gets or sets the account number a second time, because a wrong one can only be found days later.
    /// </summary>
    public string AccountNumberAgain { get; set; }

    /// <summary>
    /// Gets or sets the party the account is of.
    /// </summary>
    [BindNever]
    public PartyRef Party { get; set; }

    /// <summary>
    /// Gets or sets the party's name.
    /// </summary>
    [BindNever]
    public string PartyName { get; set; }
}
