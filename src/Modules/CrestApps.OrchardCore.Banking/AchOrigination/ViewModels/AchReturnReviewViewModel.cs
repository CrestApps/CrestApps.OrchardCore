using CrestApps.OrchardCore.Banking.AchOrigination.Models;
using Microsoft.AspNetCore.Mvc.ModelBinding;
using OrchardCore.DisplayManagement;

namespace CrestApps.OrchardCore.Banking.AchOrigination.ViewModels;

/// <summary>
/// The page that records what a person did about a return or a notice the site could not settle.
/// </summary>
public class AchReturnReviewViewModel
{
    /// <summary>
    /// Gets or sets what the person found out or did.
    /// </summary>
    public string Note { get; set; }

    /// <summary>
    /// Gets or sets the return or the notice.
    /// </summary>
    [BindNever]
    public AchReturnItem Item { get; set; }

    /// <summary>
    /// Gets or sets the editor of the page's fields.
    /// </summary>
    [BindNever]
    public IShape Editor { get; set; }
}
