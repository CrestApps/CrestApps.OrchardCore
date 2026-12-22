using CrestApps.OrchardCore.Parties.Models;
using CrestApps.OrchardCore.PaymentAuthorizations.Models;
using Microsoft.AspNetCore.Mvc.ModelBinding;

namespace CrestApps.OrchardCore.Checkout.BankDebits.ViewModels;

/// <summary>
/// The form that says which payments from a bank account its owner allows, before they read and sign the authorization.
/// </summary>
public class AuthorizeBankPaymentsViewModel
{
    /// <summary>
    /// Gets or sets who owns the bank account. The rules for a consumer's account protect them more.
    /// </summary>
    public BankAccountHolderType? HolderType { get; set; }

    /// <summary>
    /// Gets or sets a value indicating whether every amount the party owes is allowed, and not only the one payment.
    /// </summary>
    public bool AllowsAll { get; set; }

    /// <summary>
    /// Gets or sets the most one payment may take, with a point before the decimals. It is used when every amount owed is allowed.
    /// </summary>
    public string MaxAmount { get; set; }

    /// <summary>
    /// Gets or sets the ID of the one balance to allow, or <see langword="null"/>.
    /// </summary>
    public string TransactionId { get; set; }

    /// <summary>
    /// Gets or sets the full name of the person who signs, asked for when the site only knows their login name.
    /// </summary>
    public string SignerName { get; set; }

    /// <summary>
    /// Gets or sets a value indicating whether the form asks who signs.
    /// </summary>
    [BindNever]
    public bool AsksSignerName { get; set; }

    /// <summary>
    /// Gets or sets the title of the balance.
    /// </summary>
    [BindNever]
    public string BalanceTitle { get; set; }

    /// <summary>
    /// Gets or sets what is owed on the balance, with its currency.
    /// </summary>
    [BindNever]
    public string BalanceAmount { get; set; }

    /// <summary>
    /// Gets or sets the name of the account and its last digits.
    /// </summary>
    [BindNever]
    public string AccountName { get; set; }

    /// <summary>
    /// Gets or sets the ID of the bank account.
    /// </summary>
    [BindNever]
    public string AccountId { get; set; }

    /// <summary>
    /// Gets or sets the party.
    /// </summary>
    [BindNever]
    public PartyRef Party { get; set; }

    /// <summary>
    /// Gets or sets the party's name.
    /// </summary>
    [BindNever]
    public string PartyName { get; set; }
}
