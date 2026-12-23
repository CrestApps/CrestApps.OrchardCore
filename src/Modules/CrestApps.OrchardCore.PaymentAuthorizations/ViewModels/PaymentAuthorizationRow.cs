using CrestApps.OrchardCore.PaymentAuthorizations.Models;

namespace CrestApps.OrchardCore.PaymentAuthorizations.ViewModels;

/// <summary>
/// A payment authorization in a list, for staff and for the payer.
/// </summary>
public class PaymentAuthorizationRow
{
    /// <summary>
    /// Gets or sets the authorization.
    /// </summary>
    public PaymentAuthorization Authorization { get; set; }

    /// <summary>
    /// Gets or sets the state it is in today.
    /// </summary>
    public PaymentAuthorizationStatus Status { get; set; }

    /// <summary>
    /// Gets or sets the name of the payment rail.
    /// </summary>
    public string RailName { get; set; }

    /// <summary>
    /// Gets or sets the most one payment may take, in the site's money format with the code of the currency.
    /// </summary>
    public string MaxAmount { get; set; }

    /// <summary>
    /// Gets or sets what it really covers, in words.
    /// </summary>
    public string Coverage { get; set; }

    /// <summary>
    /// Gets or sets the extra wording about the payments, which changes nothing about what it covers.
    /// </summary>
    public string Description { get; set; }

    /// <summary>
    /// Gets or sets how often a payment is allowed, in words.
    /// </summary>
    public string Frequency { get; set; }

    /// <summary>
    /// Gets or sets whether the signed-in user is the one who has to sign it.
    /// </summary>
    public bool CanSign { get; set; }
}
