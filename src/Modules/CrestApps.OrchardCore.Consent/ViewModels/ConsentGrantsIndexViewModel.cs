using CrestApps.OrchardCore.Consent.Grants;
using Microsoft.AspNetCore.Mvc.ModelBinding;
using OrchardCore.Admin;

namespace CrestApps.OrchardCore.Consent.ViewModels;

/// <summary>
/// The page that lists the consents.
/// </summary>
public class ConsentGrantsIndexViewModel
{
    /// <summary>
    /// Gets or sets the search and the filters.
    /// </summary>
    public ConsentGrantsListOptions Options { get; set; } = new();

    /// <summary>
    /// Gets or sets the list.
    /// </summary>
    [BindNever]
    public AdminListContext<ConsentGrant> List { get; set; }

    /// <summary>
    /// Gets or sets a value indicating whether the user may record consents.
    /// </summary>
    [BindNever]
    public bool CanManage { get; set; }
}
