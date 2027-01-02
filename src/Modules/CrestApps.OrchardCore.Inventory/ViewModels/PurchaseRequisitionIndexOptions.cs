using Microsoft.AspNetCore.Mvc.ModelBinding;
using Microsoft.AspNetCore.Mvc.Rendering;

namespace CrestApps.OrchardCore.Inventory.ViewModels;

/// <summary>
/// The search and filter of Commerce › Requisitions.
/// </summary>
public class PurchaseRequisitionIndexOptions
{
    /// <summary>
    /// Gets or sets the start of a number, or a word of a title, to find.
    /// </summary>
    public string Search { get; set; }

    /// <summary>
    /// Gets or sets the requisitions shown: a status, <c>all</c>, or empty for the open ones.
    /// </summary>
    public string Show { get; set; }

    [BindNever]
    public List<SelectListItem> Filters { get; set; } = [];
}
