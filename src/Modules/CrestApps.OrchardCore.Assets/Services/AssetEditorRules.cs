using CrestApps.OrchardCore.Addresses.Models;
using CrestApps.OrchardCore.Assets.Models;
using CrestApps.OrchardCore.Assets.ViewModels;
using Asset = CrestApps.OrchardCore.Assets.Models.Asset;

namespace CrestApps.OrchardCore.Assets.Services;

/// <summary>
/// How the main section of the asset editor fills its values from an asset and writes them back, shared by the editor's
/// display driver and the <c>saveAsset</c> AI tool, so both keep the same rules: only the type's attributes are kept, a
/// moved address loses its coordinates, and the vehicle and fleet details are kept only for the business's own assets
/// of a type that has them.
/// </summary>
internal static class AssetEditorRules
{
    /// <summary>
    /// The asset categories Fleet books, stocks and drives.
    /// </summary>
    public static readonly AssetCategory[] FleetCategories = [AssetCategory.Vehicle, AssetCategory.Equipment, AssetCategory.Tool];

    /// <summary>
    /// Fills the editor's values from an asset.
    /// </summary>
    /// <param name="model">The editor's values.</param>
    /// <param name="asset">The asset.</param>
    /// <param name="isNew">Whether the asset is new.</param>
    public static void Fill(AssetEditViewModel model, Asset asset, bool isNew)
    {
        model.AssetId = isNew ? null : asset.ItemId;
        model.AssetTypeId = asset.AssetTypeId;
        model.Number = asset.Number;
        model.Name = asset.Name;
        model.SerialNumber = asset.SerialNumber;
        model.Manufacturer = asset.Manufacturer;
        model.Model = asset.Model;
        model.Status = asset.Status;
        model.OwnerKind = asset.OwnerKind;
        model.OwnerId = asset.OwnerId;
        model.ParentAssetId = asset.ParentAssetId;
        model.InstallDate = asset.InstallDate;
        model.AddressLine1 = asset.Location?.AddressLine1;
        model.City = asset.Location?.City;
        model.Region = asset.Location?.Region;
        model.PostalCode = asset.Location?.PostalCode;
        model.Country = asset.Location?.Country;
        model.WarrantyStart = asset.Warranty?.StartDate;
        model.WarrantyEnd = asset.Warranty?.EndDate;
        model.WarrantyProvider = asset.Warranty?.Provider;
        model.AttributeValues = new Dictionary<string, string>(asset.Attributes ?? [], StringComparer.OrdinalIgnoreCase);
        model.Documents = string.Join(Environment.NewLine, asset.Documents ?? []);
        model.Schedulable = asset.Fleet?.Schedulable ?? false;
        model.CarriesStock = asset.Fleet?.CarriesStock ?? false;
        model.Plate = asset.Fleet?.Plate;
        model.Vin = asset.Fleet?.Vin;
        model.Capacity = asset.Fleet?.Capacity;
        model.FuelType = asset.Fleet?.FuelType;
    }

    /// <summary>
    /// Writes the editor's values to an asset, as a post of the editor does.
    /// </summary>
    /// <param name="asset">The asset.</param>
    /// <param name="model">The editor's values.</param>
    /// <param name="type">The asset type the values name, or <see langword="null"/> when there is none.</param>
    /// <param name="fleet">Whether the Fleet feature is on.</param>
    public static void Apply(Asset asset, AssetEditViewModel model, AssetType type, bool fleet)
    {
        asset.AssetTypeId = type?.ItemId;
        asset.Number = Blank(model.Number);
        asset.Name = model.Name?.Trim();
        asset.SerialNumber = Blank(model.SerialNumber);
        asset.Manufacturer = Blank(model.Manufacturer);
        asset.Model = Blank(model.Model);
        asset.Status = model.Status;
        asset.OwnerKind = model.OwnerKind;
        asset.OwnerId = model.OwnerKind == AssetOwnerKind.Internal ? null : Blank(model.OwnerIds?.GetValueOrDefault(model.OwnerKind.ToString()) ?? model.OwnerId);
        asset.ParentAssetId = Blank(model.ParentAssetId);
        asset.InstallDate = model.InstallDate;
        asset.Location = MakeAddress(model, asset.Location);
        asset.Warranty = new AssetWarranty { StartDate = model.WarrantyStart, EndDate = model.WarrantyEnd, Provider = Blank(model.WarrantyProvider), Terms = asset.Warranty?.Terms };
        asset.Attributes = new Dictionary<string, string>(
            (type?.Attributes ?? []).Select(attribute => (attribute.Name, Value: model.AttributeValues?.GetValueOrDefault(attribute.Name))).Where(entry => !string.IsNullOrWhiteSpace(entry.Value)).Select(entry => KeyValuePair.Create(entry.Name, entry.Value.Trim())),
            StringComparer.OrdinalIgnoreCase);
        asset.Documents = [.. (model.Documents ?? string.Empty).Split(['\r', '\n'], StringSplitOptions.RemoveEmptyEntries | StringSplitOptions.TrimEntries)];

        // A vehicle's plate and VIN are kept with or without Fleet; booking, stock, capacity and fuel are Fleet's. Both are
        // for the business's own vehicles and equipment.
        if (HasVehicleDetails(type, fleet) && model.OwnerKind == AssetOwnerKind.Internal)
        {
            asset.Fleet ??= new AssetFleet();
            asset.Fleet.Plate = Blank(model.Plate);
            asset.Fleet.Vin = Blank(model.Vin);
        }

        if (HasFleetDetails(type, fleet) && model.OwnerKind == AssetOwnerKind.Internal)
        {
            asset.Fleet ??= new AssetFleet();
            asset.Fleet.Schedulable = model.Schedulable;
            asset.Fleet.CarriesStock = model.CarriesStock;
            asset.Fleet.Capacity = Blank(model.Capacity);
            asset.Fleet.FuelType = Blank(model.FuelType);
        }
    }

    /// <summary>
    /// Gets whether assets of a type have a plate and a VIN: vehicles, and with Fleet, its equipment and tools too.
    /// </summary>
    /// <param name="type">The asset type.</param>
    /// <param name="fleet">Whether the Fleet feature is on.</param>
    /// <returns>Whether they have them.</returns>
    public static bool HasVehicleDetails(AssetType type, bool fleet)
        => type is not null && (type.Category == AssetCategory.Vehicle || (fleet && FleetCategories.Contains(type.Category)));

    /// <summary>
    /// Gets whether assets of a type have the fleet details: whether they can be booked, carry stock, their capacity and fuel.
    /// </summary>
    /// <param name="type">The asset type.</param>
    /// <param name="fleet">Whether the Fleet feature is on.</param>
    /// <returns>Whether they have them.</returns>
    public static bool HasFleetDetails(AssetType type, bool fleet)
        => fleet && type is not null && FleetCategories.Contains(type.Category);

    /// <summary>
    /// Sets who drives a fleet asset by default, as the Fleet card of the editor does; an asset without fleet details has none.
    /// </summary>
    /// <param name="asset">The asset.</param>
    /// <param name="workerId">The staff member, or <see langword="null"/> for nobody.</param>
    public static void ApplyDefaultDriver(Asset asset, string workerId)
    {
        if (asset.Fleet is null)
        {
            return;
        }

        asset.Fleet.DefaultDriverWorkerId = Blank(workerId);
    }

    private static Address MakeAddress(AssetEditViewModel model, Address existing)
    {
        if (string.IsNullOrWhiteSpace(model.AddressLine1) && string.IsNullOrWhiteSpace(model.City) && string.IsNullOrWhiteSpace(model.PostalCode))
        {
            return null;
        }

        // A moved address loses its old coordinates.
        var same = existing is not null && existing.AddressLine1 == Blank(model.AddressLine1) && existing.City == Blank(model.City) && existing.PostalCode == Blank(model.PostalCode) && existing.Country == Blank(model.Country);

        return new Address
        {
            AddressLine1 = Blank(model.AddressLine1),
            City = Blank(model.City),
            Region = Blank(model.Region),
            PostalCode = Blank(model.PostalCode),
            Country = Blank(model.Country)?.ToUpperInvariant(),
            Latitude = same ? existing.Latitude : null,
            Longitude = same ? existing.Longitude : null,
            GeocodedUtc = same ? existing.GeocodedUtc : null,
            GeocodeSource = same ? existing.GeocodeSource : null,
        };
    }

    private static string Blank(string value)
        => string.IsNullOrWhiteSpace(value) ? null : value.Trim();
}
