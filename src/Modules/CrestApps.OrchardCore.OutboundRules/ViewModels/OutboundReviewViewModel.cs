using Microsoft.AspNetCore.Mvc.ModelBinding;
using Microsoft.AspNetCore.Mvc.Rendering;
using OrchardCore.DisplayManagement;

namespace CrestApps.OrchardCore.OutboundRules.ViewModels;

/// <summary>
/// States that a lawyer reviewed the rules of some places.
/// </summary>
public class OutboundReviewViewModel
{
    /// <summary>
    /// Gets or sets the codes of the places.
    /// </summary>
    public string[] Places { get; set; } = [];

    /// <summary>
    /// Gets or sets the lawyer.
    /// </summary>
    public string Reviewer { get; set; }

    /// <summary>
    /// Gets or sets where the review is kept.
    /// </summary>
    public string Reference { get; set; }

    /// <summary>
    /// Gets or sets the last day the review counts.
    /// </summary>
    public DateOnly? ReviewDue { get; set; }

    /// <summary>
    /// Gets or sets a value indicating whether the user states that the rules were reviewed.
    /// </summary>
    public bool IsStated { get; set; }

    /// <summary>
    /// Gets or sets the places to choose from.
    /// </summary>
    [BindNever]
    public IReadOnlyList<SelectListItem> PlaceOptions { get; set; } = [];

    /// <summary>
    /// Gets or sets the first day a review can count until.
    /// </summary>
    [BindNever]
    public DateOnly FirstDue { get; set; }

    /// <summary>
    /// Gets or sets the last day a review can count until.
    /// </summary>
    [BindNever]
    public DateOnly LastDue { get; set; }

    /// <summary>
    /// Gets or sets the form.
    /// </summary>
    [BindNever]
    public IShape Editor { get; set; }
}
