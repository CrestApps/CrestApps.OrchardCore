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
    /// Gets or sets the payments the person says were not returned.
    /// </summary>
    public IList<string> NotReturned { get; set; } = [];

    /// <summary>
    /// Gets or sets the payments the return keeps from being recorded as paid, those the person may act on.
    /// </summary>
    [BindNever]
    public IReadOnlyList<AchOriginatedEntry> Payments { get; set; } = [];

    /// <summary>
    /// Gets or sets a value indicating whether the return can be applied to one of the payments.
    /// </summary>
    [BindNever]
    public bool CanApply { get; set; }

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
