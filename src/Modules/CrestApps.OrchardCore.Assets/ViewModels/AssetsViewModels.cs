using CrestApps.OrchardCore.Addresses.Core.Editing;
using CrestApps.OrchardCore.Assets.Models;
using Microsoft.AspNetCore.Mvc.ModelBinding;
using Microsoft.AspNetCore.Mvc.Rendering;
using OrchardCore.Admin;
using Asset = CrestApps.OrchardCore.Assets.Models.Asset;
using OrchardCore.DisplayManagement;

namespace CrestApps.OrchardCore.Assets.ViewModels;

/// <summary>
/// A row of the asset type list.
/// </summary>
public sealed class AssetTypeRow
{
    /// <summary>
    /// Gets or sets the type.
    /// </summary>
    public AssetType Type { get; set; }

    /// <summary>
    /// Gets or sets how many assets are of the type.
    /// </summary>
    public int AssetCount { get; set; }
}

/// <summary>
/// A row of the asset list.
/// </summary>
public sealed class AssetRow
{
    /// <summary>
    /// Gets or sets the asset.
    /// </summary>
    public Asset Asset { get; set; }

    /// <summary>
    /// Gets or sets its type's name.
    /// </summary>
    public string TypeName { get; set; }

    /// <summary>
    /// Gets or sets the name of the asset it is part of.
    /// </summary>
    public string ParentName { get; set; }

    /// <summary>
    /// Gets or sets the name of the customer, company or contact that owns it.
    /// </summary>
    public string OwnerName { get; set; }

    /// <summary>
    /// Gets or sets today, for the warranty.
    /// </summary>
    public DateOnly Today { get; set; }
}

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

/// <summary>
/// An attribute row of the asset type editor.
/// </summary>
public class AssetAttributeEditModel
{
    /// <summary>
    /// Gets or sets the name.
    /// </summary>
    public string Name { get; set; }

    /// <summary>
    /// Gets or sets the kind of value.
    /// </summary>
    public AssetAttributeKind Kind { get; set; }
}

/// <summary>
/// A meter row of the asset type editor.
/// </summary>
public class MeterEditModel
{
    /// <summary>
    /// Gets or sets the name.
    /// </summary>
    public string Name { get; set; }

    /// <summary>
    /// Gets or sets the unit.
    /// </summary>
    public string Unit { get; set; }

    /// <summary>
    /// Gets or sets a value indicating whether it only goes up.
    /// </summary>
    public bool Cumulative { get; set; } = true;
}

/// <summary>
/// The main section of the asset editor, the <c>AssetFields_Edit</c> shape.
/// </summary>
/// <remarks>
/// It is the model of a shape, so it has no member named like one of <c>IShape</c>'s (<c>Id</c>, <c>Attributes</c>).
/// </remarks>
public class AssetEditViewModel
{
    /// <summary>
    /// Gets or sets the identifier, or <see langword="null"/> for a new asset.
    /// </summary>
    [BindNever]
    public string AssetId { get; set; }

    /// <summary>
    /// Gets or sets the type.
    /// </summary>
    public string AssetTypeId { get; set; }

    /// <summary>
    /// Gets or sets the asset number, or empty for the next one.
    /// </summary>
    public string Number { get; set; }

    /// <summary>
    /// Gets or sets the name.
    /// </summary>
    public string Name { get; set; }

    /// <summary>
    /// Gets or sets the serial number.
    /// </summary>
    public string SerialNumber { get; set; }

    /// <summary>
    /// Gets or sets the manufacturer.
    /// </summary>
    public string Manufacturer { get; set; }

    /// <summary>
    /// Gets or sets the model.
    /// </summary>
    public string Model { get; set; }

    /// <summary>
    /// Gets or sets the state.
    /// </summary>
    public AssetStatus Status { get; set; }

    /// <summary>
    /// Gets or sets who owns it.
    /// </summary>
    public AssetOwnerKind OwnerKind { get; set; }

    /// <summary>
    /// Gets or sets the customer or company that owns it.
    /// </summary>
    public string OwnerId { get; set; }

    /// <summary>
    /// Gets or sets the owner picked for each kind, as the pickers post them.
    /// </summary>
    public Dictionary<string, string> OwnerIds { get; set; } = new(StringComparer.OrdinalIgnoreCase);

    /// <summary>
    /// Gets or sets the kinds of owner that can be picked.
    /// </summary>
    [BindNever]
    public IList<AssetOwnerKind> OwnerKinds { get; set; } = [];

    /// <summary>
    /// Gets or sets the current owner's name.
    /// </summary>
    [BindNever]
    public string OwnerName { get; set; }

    /// <summary>
    /// Gets or sets the asset it is part of.
    /// </summary>
    public string ParentAssetId { get; set; }

    /// <summary>
    /// Gets or sets when it was installed.
    /// </summary>
    public DateOnly? InstallDate { get; set; }

    /// <summary>
    /// Gets or sets where the asset is, entered with the Addresses editor.
    /// </summary>
    public AddressEditorViewModel Location { get; set; }

    /// <summary>
    /// Gets or sets the warranty's first day.
    /// </summary>
    public DateOnly? WarrantyStart { get; set; }

    /// <summary>
    /// Gets or sets the warranty's last day.
    /// </summary>
    public DateOnly? WarrantyEnd { get; set; }

    /// <summary>
    /// Gets or sets who gives the warranty.
    /// </summary>
    public string WarrantyProvider { get; set; }

    /// <summary>
    /// Gets or sets the attribute values, by name.
    /// </summary>
    public Dictionary<string, string> AttributeValues { get; set; } = new(StringComparer.OrdinalIgnoreCase);

    /// <summary>
    /// Gets or sets the documents, one media path a line, when the media library is off.
    /// </summary>
    public string Documents { get; set; }

    /// <summary>
    /// Gets or sets the documents picked from the media library: the media picker's list of items, as JSON.
    /// </summary>
    public string DocumentPaths { get; set; }

    /// <summary>
    /// Gets or sets a value indicating whether it is booked for visits.
    /// </summary>
    public bool Schedulable { get; set; }

    /// <summary>
    /// Gets or sets a value indicating whether it carries stock.
    /// </summary>
    public bool CarriesStock { get; set; }

    /// <summary>
    /// Gets or sets the registration plate.
    /// </summary>
    public string Plate { get; set; }

    /// <summary>
    /// Gets or sets the vehicle identification number.
    /// </summary>
    public string Vin { get; set; }

    /// <summary>
    /// Gets or sets what it carries.
    /// </summary>
    public string Capacity { get; set; }

    /// <summary>
    /// Gets or sets the fuel type.
    /// </summary>
    public string FuelType { get; set; }

    /// <summary>
    /// Gets or sets the type.
    /// </summary>
    [BindNever]
    public AssetType Type { get; set; }

    /// <summary>
    /// Gets or sets the types.
    /// </summary>
    [BindNever]
    public IList<SelectListItem> TypeOptions { get; set; } = [];

    /// <summary>
    /// Gets or sets the assets it can be part of.
    /// </summary>
    [BindNever]
    public IList<SelectListItem> ParentOptions { get; set; } = [];

    /// <summary>
    /// Gets or sets a value indicating whether the fleet section shows.
    /// </summary>
    [BindNever]
    public bool ShowFleet { get; set; }

    /// <summary>
    /// Gets or sets a value indicating whether the plate and VIN are shown: for vehicles, and for equipment and tools
    /// when Fleet is on.
    /// </summary>
    public bool ShowVehicle { get; set; }
}

/// <summary>
/// An asset's page.
/// </summary>
public class AssetDetailsViewModel
{
    /// <summary>
    /// Gets or sets the asset.
    /// </summary>
    [BindNever]
    public Asset Asset { get; set; }

    /// <summary>
    /// Gets or sets what other modules show about the asset: the DetailAdmin display of their drivers of
    /// <see cref="Asset"/>, rendered under the asset's own cards.
    /// </summary>
    [BindNever]
    public IShape Sections { get; set; }

    /// <summary>
    /// Gets or sets its type.
    /// </summary>
    [BindNever]
    public AssetType Type { get; set; }

    /// <summary>
    /// Gets or sets the assets it is inside, from the top down.
    /// </summary>
    [BindNever]
    public IReadOnlyList<Asset> Ancestors { get; set; } = [];

    /// <summary>
    /// Gets or sets the assets inside it.
    /// </summary>
    [BindNever]
    public IReadOnlyList<Asset> Children { get; set; } = [];

    /// <summary>
    /// Gets or sets its meter readings, newest first.
    /// </summary>
    [BindNever]
    public IReadOnlyList<AssetMeterReading> Readings { get; set; } = [];

    /// <summary>
    /// Gets or sets today.
    /// </summary>
    [BindNever]
    public DateOnly Today { get; set; }

    /// <summary>
    /// Gets or sets a value indicating whether the user can change it.
    /// </summary>
    [BindNever]
    public bool CanManage { get; set; }

    /// <summary>
    /// Gets or sets the name of the customer, company or contact that owns it.
    /// </summary>
    [BindNever]
    public string OwnerName { get; set; }

    /// <summary>
    /// Gets or sets the meter of a new reading.
    /// </summary>
    public string Meter { get; set; }

    /// <summary>
    /// Gets or sets the value of a new reading.
    /// </summary>
    public decimal? Value { get; set; }
}

/// <summary>
/// An attribute row of the asset type editor, as one row of its repeater.
/// </summary>
/// <param name="Prefix">The list's field name.</param>
/// <param name="Key">The row's key, or <c>__KEY__</c> in the repeater's template.</param>
/// <param name="Row">The row.</param>
public sealed record AssetAttributeRowEditor(string Prefix, string Key, AssetAttributeEditModel Row);

/// <summary>
/// A meter row of the asset type editor, as one row of its repeater.
/// </summary>
/// <param name="Prefix">The list's field name.</param>
/// <param name="Key">The row's key, or <c>__KEY__</c> in the repeater's template.</param>
/// <param name="Row">The row.</param>
public sealed record MeterRowEditor(string Prefix, string Key, MeterEditModel Row);
