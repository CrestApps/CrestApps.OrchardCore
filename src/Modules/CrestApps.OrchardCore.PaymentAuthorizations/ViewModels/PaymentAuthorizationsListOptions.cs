using CrestApps.OrchardCore.PaymentAuthorizations.Models;

namespace CrestApps.OrchardCore.PaymentAuthorizations.ViewModels;

/// <summary>
/// The search and filters of the payment authorizations list.
/// </summary>
public class PaymentAuthorizationsListOptions
{
    /// <summary>
    /// Gets or sets the text to search for.
    /// </summary>
    public string Search { get; set; }

    /// <summary>
    /// Gets or sets the state to list, or <see langword="null"/> for every state.
    /// </summary>
    public PaymentAuthorizationStatus? Status { get; set; }

    /// <summary>
    /// Gets or sets the payment rail to list, or empty for every rail.
    /// </summary>
    public string Rail { get; set; }

    /// <summary>
    /// Gets or sets the payer to list, as <c>Kind:Id</c>, or empty for every payer.
    /// </summary>
    public string Payer { get; set; }
}
