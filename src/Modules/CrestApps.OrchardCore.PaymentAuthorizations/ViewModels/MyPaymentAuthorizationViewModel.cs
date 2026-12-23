using Microsoft.AspNetCore.Mvc.ModelBinding;

namespace CrestApps.OrchardCore.PaymentAuthorizations.ViewModels;

/// <summary>
/// One of the payer's authorizations.
/// </summary>
public class MyPaymentAuthorizationViewModel
{
    /// <summary>
    /// Gets or sets the authorization, in words.
    /// </summary>
    [BindNever]
    public PaymentAuthorizationRow Row { get; set; }

    /// <summary>
    /// Gets or sets whether it was signed and granted.
    /// </summary>
    [BindNever]
    public bool IsSigned { get; set; }

    /// <summary>
    /// Gets or sets whether there is a signed copy to download. A text that can't be written as a PDF has none.
    /// </summary>
    [BindNever]
    public bool HasSignedCopy { get; set; }

    /// <summary>
    /// Gets or sets whether the payer confirmed that they want to revoke it.
    /// </summary>
    public bool Confirm { get; set; }

    /// <summary>
    /// Gets or sets why it is revoked.
    /// </summary>
    public string Reason { get; set; }
}
