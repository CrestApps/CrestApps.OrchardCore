using Microsoft.AspNetCore.Mvc.ModelBinding;

namespace CrestApps.OrchardCore.Subscriptions.ViewModels;

/// <summary>
/// The terms a person who has or buys a site accepts.
/// </summary>
public class SiteTermsViewModel
{
    /// <summary>
    /// Gets or sets whether the person accepts them.
    /// </summary>
    public bool Accept { get; set; }

    /// <summary>
    /// Gets or sets which versions were shown, so a text that changed while it was read is never accepted unread.
    /// </summary>
    public string Shown { get; set; }

    /// <summary>
    /// Gets or sets the page to go to next.
    /// </summary>
    public string ReturnUrl { get; set; }

    /// <summary>
    /// Gets or sets the statement agreed to.
    /// </summary>
    [BindNever]
    public string ConsentText { get; set; }

    /// <summary>
    /// Gets or sets whether the person accepted an earlier version of one of them.
    /// </summary>
    [BindNever]
    public bool AcceptedBefore { get; set; }

    /// <summary>
    /// Gets or sets the texts.
    /// </summary>
    [BindNever]
    public IReadOnlyList<SiteTermsText> Texts { get; set; } = [];
}
