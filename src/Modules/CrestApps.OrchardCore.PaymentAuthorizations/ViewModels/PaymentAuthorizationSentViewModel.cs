using CrestApps.OrchardCore.PaymentAuthorizations.Models;

namespace CrestApps.OrchardCore.PaymentAuthorizations.ViewModels;

/// <summary>
/// The page shown once after a signing link is made that was not e-mailed: the link to copy and send.
/// </summary>
public class PaymentAuthorizationSentViewModel
{
    /// <summary>
    /// Gets or sets the authorization.
    /// </summary>
    public PaymentAuthorization Authorization { get; set; }

    /// <summary>
    /// Gets or sets the signing link.
    /// </summary>
    public string SignUrl { get; set; }

    /// <summary>
    /// Gets or sets whether an e-mail was asked for and could not be sent.
    /// </summary>
    public bool EmailFailed { get; set; }
}
