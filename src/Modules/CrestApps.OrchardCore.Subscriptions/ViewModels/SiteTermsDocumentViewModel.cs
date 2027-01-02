namespace CrestApps.OrchardCore.Subscriptions.ViewModels;

/// <summary>
/// The settings of a waiver document that the people who buy a site accept.
/// </summary>
public class SiteTermsDocumentViewModel
{
    /// <summary>
    /// Gets or sets whether the people who buy a site accept it.
    /// </summary>
    public bool AskBuyers { get; set; }

    /// <summary>
    /// Gets or sets whether its text is approved for live sales.
    /// </summary>
    public bool IsApproved { get; set; }
}
