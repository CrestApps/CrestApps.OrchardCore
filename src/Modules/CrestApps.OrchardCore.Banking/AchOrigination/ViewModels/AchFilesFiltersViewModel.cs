using Microsoft.AspNetCore.Mvc.Rendering;

namespace CrestApps.OrchardCore.Banking.AchOrigination.ViewModels;

/// <summary>
/// The filters in the toolbar of the ACH files list.
/// </summary>
public class AchFilesFiltersViewModel
{
    /// <summary>
    /// Gets or sets the originators to choose from.
    /// </summary>
    public IList<SelectListItem> ProfileOptions { get; set; } = [];

    /// <summary>
    /// Gets or sets the statuses to choose from.
    /// </summary>
    public IList<SelectListItem> StatusOptions { get; set; } = [];
}
