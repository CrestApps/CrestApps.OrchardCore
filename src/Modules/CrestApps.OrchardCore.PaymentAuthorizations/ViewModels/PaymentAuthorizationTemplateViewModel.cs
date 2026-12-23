using Microsoft.AspNetCore.Mvc.ModelBinding;

namespace CrestApps.OrchardCore.PaymentAuthorizations.ViewModels;

/// <summary>
/// The text of one payment rail in the settings.
/// </summary>
public class PaymentAuthorizationTemplateViewModel
{
    /// <summary>
    /// Gets or sets the key of the rail.
    /// </summary>
    public string Rail { get; set; }

    /// <summary>
    /// Gets or sets the site's text.
    /// </summary>
    public string Text { get; set; }

    /// <summary>
    /// Gets or sets the name of the rail.
    /// </summary>
    [BindNever]
    public string Name { get; set; }

    /// <summary>
    /// Gets or sets the built-in draft.
    /// </summary>
    [BindNever]
    public string DefaultText { get; set; }

    /// <summary>
    /// Gets or sets the version of the site's text.
    /// </summary>
    [BindNever]
    public int Version { get; set; }
}
