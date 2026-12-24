namespace CrestApps.OrchardCore.PaymentAuthorizations.Models;

/// <summary>
/// Who revokes an authorization, and why.
/// </summary>
public sealed class PaymentAuthorizationRevoke
{
    /// <summary>
    /// Gets or sets the authorization.
    /// </summary>
    public string AuthorizationId { get; set; }

    /// <summary>
    /// Gets or sets the user who revokes it.
    /// </summary>
    public string UserId { get; set; }

    /// <summary>
    /// Gets or sets whether that user acts for the payer.
    /// </summary>
    public bool ByPayer { get; set; }

    /// <summary>
    /// Gets or sets why.
    /// </summary>
    public string Reason { get; set; }
}
