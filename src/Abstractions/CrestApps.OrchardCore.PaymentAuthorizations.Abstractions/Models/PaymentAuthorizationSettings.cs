namespace CrestApps.OrchardCore.PaymentAuthorizations.Models;

/// <summary>
/// The site's settings of Payment Authorizations. Change the texts through
/// <see cref="Services.IPaymentAuthorizationTextService"/>, which keeps their versions.
/// </summary>
public sealed class PaymentAuthorizationSettings
{
    /// <summary>
    /// The years kept unless the site says otherwise.
    /// </summary>
    public const int DefaultRetentionYears = 2;

    /// <summary>
    /// The most years the site can choose.
    /// </summary>
    public const int MaxRetentionYears = 50;

    /// <summary>
    /// Gets or sets how many years an authorization and its evidence are kept after it was revoked or ended. Check the
    /// time with an attorney.
    /// </summary>
    public int RetentionYears { get; set; } = DefaultRetentionYears;

    /// <summary>
    /// Gets or sets the name of the business in the texts, or empty for the site's name.
    /// </summary>
    public string CompanyName { get; set; }

    /// <summary>
    /// Gets or sets how a payer revokes an authorization, shown in the texts, or empty for the built-in instructions.
    /// </summary>
    public string RevocationInstructions { get; set; }

    /// <summary>
    /// Gets or sets the site's own texts by rail.
    /// </summary>
    public IDictionary<string, PaymentAuthorizationTemplate> Templates { get; set; } = new Dictionary<string, PaymentAuthorizationTemplate>(StringComparer.Ordinal);
}
