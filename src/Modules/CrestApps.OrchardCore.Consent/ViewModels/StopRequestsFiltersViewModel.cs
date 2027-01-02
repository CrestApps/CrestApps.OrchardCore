using Microsoft.AspNetCore.Mvc.Rendering;

namespace CrestApps.OrchardCore.Consent.ViewModels;

/// <summary>
/// The filter in the toolbar of the possible stops.
/// </summary>
public class StopRequestsFiltersViewModel
{
    /// <summary>
    /// Gets or sets the states to choose from.
    /// </summary>
    public IReadOnlyList<SelectListItem> States { get; set; } = [];
}
