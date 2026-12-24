using CrestApps.OrchardCore.Banking.BankDebits.Models;
using CrestApps.OrchardCore.Banking.Models;
using CrestApps.OrchardCore.PaymentAuthorizations.Models;

namespace CrestApps.OrchardCore.Checkout.BankDebits.ViewModels;

/// <summary>
/// One bank account on the storefront page, with what its owner can do next.
/// </summary>
public sealed class PartyBankAccountRow
{
    /// <summary>
    /// Gets or sets the ID of the account.
    /// </summary>
    public string Id { get; set; }

    /// <summary>
    /// Gets or sets its name.
    /// </summary>
    public string Name { get; set; }

    /// <summary>
    /// Gets or sets its number with only the last digits visible.
    /// </summary>
    public string MaskedNumber { get; set; }

    /// <summary>
    /// Gets or sets the name of its bank, or <see langword="null"/>.
    /// </summary>
    public string BankName { get; set; }

    /// <summary>
    /// Gets or sets its status.
    /// </summary>
    public BankAccountStatus Status { get; set; }

    /// <summary>
    /// Gets or sets the state of its check by small deposits, or <see langword="null"/> without one.
    /// </summary>
    public BankAccountCheckState Check { get; set; }

    /// <summary>
    /// Gets or sets a value indicating whether its owner pays from it.
    /// </summary>
    public bool PaysFrom { get; set; }

    /// <summary>
    /// Gets or sets a value indicating whether it can be debited at all: a checking or savings account in US dollars.
    /// </summary>
    public bool CanPay { get; set; }

    /// <summary>
    /// Gets or sets the authorizations for it that are active or wait to be signed.
    /// </summary>
    public IReadOnlyList<PartyBankAccountAuthorization> Authorizations { get; set; } = [];
}

/// <summary>
/// An authorization of payments from a bank account.
/// </summary>
/// <param name="Id">The ID of the authorization.</param>
/// <param name="Status">Its status today.</param>
/// <param name="Summary">What it allows.</param>
public sealed record PartyBankAccountAuthorization(string Id, PaymentAuthorizationStatus Status, string Summary);
