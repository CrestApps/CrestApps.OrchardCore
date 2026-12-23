using CrestApps.OrchardCore.Parties.Models;
using CrestApps.OrchardCore.Records;

namespace CrestApps.OrchardCore.PaymentAuthorizations.Models;

/// <summary>
/// The charge an authorization is looked for. Everything is required: a charge that leaves something out matches nothing,
/// except that a charge without <see cref="Sources"/> matches an authorization for anything the payer owes.
/// </summary>
public sealed class PaymentAuthorizationQuery
{
    /// <summary>
    /// Gets or sets who pays.
    /// </summary>
    public PartyRef Payer { get; set; }

    /// <summary>
    /// Gets or sets the key of the payment rail.
    /// </summary>
    public string Rail { get; set; }

    /// <summary>
    /// Gets or sets the reference of the saved payment method that will be charged.
    /// </summary>
    public string MethodReference { get; set; }

    /// <summary>
    /// Gets or sets the records the charge is for, the most exact one first: an invoice, then the agreement it bills.
    /// An authorization for any of them matches.
    /// </summary>
    public IReadOnlyList<RecordRef> Sources { get; set; } = [];

    /// <summary>
    /// Gets or sets the amount of the charge.
    /// </summary>
    public decimal Amount { get; set; }

    /// <summary>
    /// Gets or sets the currency of the charge.
    /// </summary>
    public string Currency { get; set; }
}
