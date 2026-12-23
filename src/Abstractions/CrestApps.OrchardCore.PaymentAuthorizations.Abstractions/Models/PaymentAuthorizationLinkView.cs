namespace CrestApps.OrchardCore.PaymentAuthorizations.Models;

/// <summary>
/// A time the signing link was shown to someone other than the signer. Whoever has the link can sign, so it belongs with
/// the evidence.
/// </summary>
public sealed class PaymentAuthorizationLinkView
{
    /// <summary>
    /// Gets or sets the user the link was shown to.
    /// </summary>
    public string UserId { get; set; }

    /// <summary>
    /// Gets or sets when it was shown, in UTC.
    /// </summary>
    public DateTime ShownUtc { get; set; }
}
