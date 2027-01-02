using CrestApps.OrchardCore.Addresses.Core.Editing;
using CrestApps.OrchardCore.Assets.Models;
using Microsoft.AspNetCore.Mvc.ModelBinding;
using Microsoft.AspNetCore.Mvc.Rendering;
using Asset = CrestApps.OrchardCore.Assets.Models.Asset;

namespace CrestApps.OrchardCore.Assets.ViewModels;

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
