namespace CrestApps.OrchardCore.PaymentAuthorizations.Models;

/// <summary>
/// The site's own text of an authorization on one rail.
/// </summary>
public sealed class PaymentAuthorizationTemplate
{
    /// <summary>
    /// Gets or sets the text, in Liquid. Empty for the built-in draft.
    /// </summary>
    public string Text { get; set; }

    /// <summary>
    /// Gets or sets the version, raised with every change of the text.
    /// </summary>
    public int Version { get; set; }
}
