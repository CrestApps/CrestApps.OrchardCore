using Microsoft.AspNetCore.Mvc.Rendering;

namespace CrestApps.OrchardCore.Banking.AchOrigination.ViewModels;

/// <summary>
/// The filters in the toolbar of the ACH returns list.
/// </summary>
public class AchReturnsFiltersViewModel
{
    /// <summary>
    /// Gets or sets the kinds to choose from.
    /// </summary>
    public IList<SelectListItem> KindOptions { get; set; } = [];

    /// <summary>
    /// Gets or sets the statuses to choose from.
    /// </summary>
    public IList<SelectListItem> StatusOptions { get; set; } = [];
}
