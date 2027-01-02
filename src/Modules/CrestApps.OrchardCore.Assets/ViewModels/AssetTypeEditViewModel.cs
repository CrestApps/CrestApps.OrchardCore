using CrestApps.OrchardCore.Assets.Models;
using Microsoft.AspNetCore.Mvc.ModelBinding;
using Asset = CrestApps.OrchardCore.Assets.Models.Asset;
using OrchardCore.DisplayManagement;

namespace CrestApps.OrchardCore.Assets.ViewModels;

/// <summary>
/// The asset type editor.
/// </summary>
public class AssetTypeEditViewModel
{
    /// <summary>
    /// Gets or sets the identifier, or <see langword="null"/> for a new type.
    /// </summary>
    public string Id { get; set; }

    /// <summary>
    /// Gets or sets the name.
    /// </summary>
    public string Name { get; set; }

    /// <summary>
    /// Gets or sets the category.
    /// </summary>
    public AssetCategory Category { get; set; }

    /// <summary>
    /// Gets or sets the description.
    /// </summary>
    public string Description { get; set; }

    /// <summary>
    /// Gets or sets whether the deployed assets of the type count toward an agreement's Assets of the account quantity.
    /// </summary>
    public bool CountsOnAgreements { get; set; }

    /// <summary>
    /// Gets or sets the attributes; rows without a name are left out.
    /// </summary>
    public List<AssetAttributeEditModel> Attributes { get; set; } = [];

    /// <summary>
    /// Gets or sets the meters; rows without a name are left out.
    /// </summary>
    public List<MeterEditModel> Meters { get; set; } = [];

    /// <summary>
    /// Gets or sets the editor, the fields of the type in their cards, built by the display drivers.
    /// </summary>
    [BindNever]
    public IShape Editor { get; set; }
}
