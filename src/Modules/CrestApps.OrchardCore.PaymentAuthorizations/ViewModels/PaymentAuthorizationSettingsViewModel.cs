using Microsoft.AspNetCore.Mvc.ModelBinding;

namespace CrestApps.OrchardCore.PaymentAuthorizations.ViewModels;

/// <summary>
/// The <b>Settings</b> → <b>Payment authorizations</b> editor.
/// </summary>
public class PaymentAuthorizationSettingsViewModel
{
    /// <summary>
    /// Gets or sets the name of the business in the texts.
    /// </summary>
    public string CompanyName { get; set; }

    /// <summary>
    /// Gets or sets the site's name, used when the business has no name here.
    /// </summary>
    [BindNever]
    public string SiteName { get; set; }

    /// <summary>
    /// Gets or sets how a payer revokes an authorization.
    /// </summary>
    public string RevocationInstructions { get; set; }

    /// <summary>
    /// Gets or sets how many years an authorization is kept after it ended.
    /// </summary>
    public int RetentionYears { get; set; }

    /// <summary>
    /// Gets or sets the texts by rail.
    /// </summary>
    public IList<PaymentAuthorizationTemplateViewModel> Templates { get; set; } = [];
}
