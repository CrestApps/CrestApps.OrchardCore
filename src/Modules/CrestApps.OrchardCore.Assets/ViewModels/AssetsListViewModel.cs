using Microsoft.AspNetCore.Mvc.ModelBinding;
using Microsoft.AspNetCore.Mvc.Rendering;
using OrchardCore.Admin;
using Asset = CrestApps.OrchardCore.Assets.Models.Asset;
using OrchardCore.DisplayManagement;

namespace CrestApps.OrchardCore.Assets.ViewModels;

/// <summary>
/// A list page of asset types or assets.
/// </summary>
public class AssetsListViewModel
{
    /// <summary>
    /// Gets or sets the search text.
    /// </summary>
    public string Q { get; set; }

    /// <summary>
    /// Gets or sets the type filter.
    /// </summary>
    public string TypeId { get; set; }

    /// <summary>
    /// Gets or sets the type category filter, such as Vehicle; ignored when a type is chosen.
    /// </summary>
    public string Category { get; set; }

    /// <summary>
    /// Gets or sets the state filter.
    /// </summary>
    public string Status { get; set; }

    /// <summary>
    /// Gets or sets the kind of owner to list the assets of.
    /// </summary>
    public string OwnerKind { get; set; }

    /// <summary>
    /// Gets or sets the owner to list the assets of.
    /// </summary>
    public string OwnerId { get; set; }

    /// <summary>
    /// Gets or sets the name of the owner listed.
    /// </summary>
    [BindNever]
    public string OwnerName { get; set; }

    /// <summary>
    /// Gets or sets the types.
    /// </summary>
    [BindNever]
    public IList<SelectListItem> TypeOptions { get; set; } = [];

    /// <summary>
    /// Gets or sets the categories of the types there are.
    /// </summary>
    [BindNever]
    public IList<SelectListItem> CategoryOptions { get; set; } = [];

    /// <summary>
    /// Gets or sets the list.
    /// </summary>
    [BindNever]
    public AdminListContext List { get; set; }
}
