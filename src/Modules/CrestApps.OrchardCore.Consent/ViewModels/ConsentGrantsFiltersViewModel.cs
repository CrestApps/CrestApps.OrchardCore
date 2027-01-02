using Microsoft.AspNetCore.Mvc.Rendering;

namespace CrestApps.OrchardCore.Consent.ViewModels;

/// <summary>
/// The filters in the toolbar of the consents.
/// </summary>
public class ConsentGrantsFiltersViewModel
{
    /// <summary>
    /// Gets or sets the channels to choose from.
    /// </summary>
    public IReadOnlyList<SelectListItem> Channels { get; set; } = [];

    /// <summary>
    /// Gets or sets the states to choose from.
    /// </summary>
    public IReadOnlyList<SelectListItem> States { get; set; } = [];
}
