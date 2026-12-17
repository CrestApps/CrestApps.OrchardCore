using System.Text.Json;
using System.Text.Json.Serialization;
using CrestApps.OrchardCore.Addresses.Core.Editing;
using CrestApps.OrchardCore.Addresses.Models;
using CrestApps.OrchardCore.Assets.Core.Indexes;
using CrestApps.OrchardCore.Assets.Core.Services;
using CrestApps.OrchardCore.Assets.Fleet;
using CrestApps.OrchardCore.Assets.Models;
using CrestApps.OrchardCore.Assets.ViewModels;
using Microsoft.AspNetCore.Mvc.Rendering;
using OrchardCore.DisplayManagement.Handlers;
using OrchardCore.DisplayManagement.Views;
using OrchardCore.Localization;
using YesSql;
using Asset = CrestApps.OrchardCore.Assets.Models.Asset;
using Microsoft.Extensions.Localization;

namespace CrestApps.OrchardCore.Assets.Drivers;

/// <summary>
/// The main section of the asset editor: details, owner and place, installation and warranty, the values the asset's
/// type records, the fleet details and the documents. Other modules add their own sections to the editor with display
/// drivers of <see cref="Asset"/>.
/// </summary>
internal sealed class AssetDisplayDriver : DisplayDriver<Asset>
{
    private static readonly LocalizationSource _detailsSource = LocalizationSource.Create<AssetDisplayDriver>("Details");
    private static readonly LocalizationSource _ownerAndPlaceSource = LocalizationSource.Create<AssetDisplayDriver>("Owner and place");
    private static readonly LocalizationSource _installationAndWarrantySource = LocalizationSource.Create<AssetDisplayDriver>("Installation and warranty");
    private static readonly LocalizationSource _typeDetailsSource = LocalizationSource.Create<AssetDisplayDriver>("Type details");
    private static readonly LocalizationSource _documentsSource = LocalizationSource.Create<AssetDisplayDriver>("Documents");
    private static readonly LocalizationSource _vehicleSource = LocalizationSource.Create<AssetDisplayDriver>("Vehicle");
    private static readonly LocalizationSource _fleetSource = LocalizationSource.Create<AssetDisplayDriver>("Fleet");

    private static readonly AssetCategory[] _fleetCategories = [AssetCategory.Vehicle, AssetCategory.Equipment, AssetCategory.Tool];

    private static readonly AddressEditorOptions _locationOptions = new() { ShowName = false, ShowCompany = false };

    private static readonly JsonSerializerOptions _mediaJson = new(JsonSerializerDefaults.Web);

    private readonly IAddressEditorService _addressEditor;
    private readonly AssetTypeManager _typeManager;
    private readonly AssetOwnerDirectory _owners;
    private readonly ISession _session;
    private readonly bool _fleet;

    internal readonly IStringLocalizer S;

    public AssetDisplayDriver(
        AssetTypeManager typeManager,
        AssetOwnerDirectory owners,
        ISession session,
        IEnumerable<FleetFeature> fleet,
        IAddressEditorService addressEditor,
        IStringLocalizer<AssetDisplayDriver> stringLocalizer)
    {
        _addressEditor = addressEditor;
        _typeManager = typeManager;
        _owners = owners;
        _session = session;
        _fleet = fleet.Any();
        S = stringLocalizer;
    }

    public override IDisplayResult Edit(Asset asset, BuildEditorContext context)
    {
        // The editor is one shape for each card, each a copy of the asset's values, so every card renders its own rows
        // while the fields keep posting under the same prefix. Each shape reads only what its card shows.
        return Combine(
            Initialize<AssetEditViewModel>("AssetFields_Edit", async model =>
            {
                FillValues(model, asset, context);
                await FillTypeAsync(model);
            }).Location(l => l.Zone("Content", "1").Card(_detailsSource, "10")),
            Initialize<AssetEditViewModel>("AssetOwner_Edit", async model =>
            {
                FillValues(model, asset, context);
                await FillOwnerAsync(model);

                model.Location = await _addressEditor.BuildAsync(asset.Location, _locationOptions);
            }).Location(l => l.Zone("Content", "2").Card(_ownerAndPlaceSource, "20")),
            Initialize<AssetEditViewModel>("AssetWarranty_Edit", model => FillValues(model, asset, context))
                .Location(l => l.Zone("Content", "3").Card(_installationAndWarrantySource, "30")),
            Initialize<AssetEditViewModel>("AssetAttributes_Edit", async model =>
            {
                FillValues(model, asset, context);
                await FillTypeAsync(model);
            }).Location(l => l.Zone("Content", "4").Card(_typeDetailsSource, "40")),
            Initialize<AssetEditViewModel>("AssetDocuments_Edit", model => FillValues(model, asset, context))
                .Location(l => l.Zone("Content", "5").Card(_documentsSource, "50")),
            Initialize<AssetEditViewModel>("AssetVehicle_Edit", async model =>
            {
                FillValues(model, asset, context);
                await FillTypeAsync(model);
            }).Location(l => l.Zone("Content", "6").Card(_vehicleSource, "55")),
            Initialize<AssetEditViewModel>("AssetFleet_Edit", async model =>
            {
                FillValues(model, asset, context);
                await FillTypeAsync(model);
            }).Location(l => l.Zone("Content", "6").Card(_fleetSource, "60")));
    }

    private static void FillValues(AssetEditViewModel model, Asset asset, BuildEditorContext context)
    {
        model.AssetId = context.IsNew ? null : asset.ItemId;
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
        model.WarrantyStart = asset.Warranty?.StartDate;
        model.WarrantyEnd = asset.Warranty?.EndDate;
        model.WarrantyProvider = asset.Warranty?.Provider;
        model.AttributeValues = new Dictionary<string, string>(asset.Attributes ?? [], StringComparer.OrdinalIgnoreCase);
        model.Documents = string.Join(Environment.NewLine, asset.Documents ?? []);
        model.DocumentPaths = JsonSerializer.Serialize((asset.Documents ?? []).Select(path => new MediaItem { Path = path }), _mediaJson);
        model.Schedulable = asset.Fleet?.Schedulable ?? false;
        model.CarriesStock = asset.Fleet?.CarriesStock ?? false;
        model.Plate = asset.Fleet?.Plate;
        model.Vin = asset.Fleet?.Vin;
        model.Capacity = asset.Fleet?.Capacity;
        model.FuelType = asset.Fleet?.FuelType;
    }

    private async Task FillTypeAsync(AssetEditViewModel model)
    {
        var types = (await _typeManager.GetAllAsync()).OrderBy(type => type.Name, StringComparer.CurrentCultureIgnoreCase).ToList();

        model.Type = types.FirstOrDefault(type => type.ItemId == model.AssetTypeId);
        model.TypeOptions = [.. types.Select(type => new SelectListItem(type.Name, type.ItemId, type.ItemId == model.AssetTypeId))];
        model.ShowFleet = _fleet && model.Type is not null && _fleetCategories.Contains(model.Type.Category);
        model.ShowVehicle = HasVehicleDetails(model.Type);
    }

    private async Task FillOwnerAsync(AssetEditViewModel model)
    {
        model.ParentOptions = [.. (await _session.QueryIndex<AssetIndex>(index => index.ItemId != model.AssetId, collection: AssetsConstants.CollectionName).ListAsync())
            .Where(index => index.ItemId != model.AssetId)
            .OrderBy(index => index.Name, StringComparer.CurrentCultureIgnoreCase)
            .Select(index => new SelectListItem($"{index.Name} ({index.Number})", index.ItemId, index.ItemId == model.ParentAssetId))];
        model.OwnerKinds = [.. _owners.Kinds.Union(model.OwnerKind == AssetOwnerKind.Internal ? [] : [model.OwnerKind])];
        model.OwnerName = model.OwnerKind == AssetOwnerKind.Internal ? null : await _owners.GetNameAsync(model.OwnerKind, model.OwnerId) ?? model.OwnerId;
    }

    public override async Task<IDisplayResult> UpdateAsync(Asset asset, UpdateEditorContext context)
    {
        var model = new AssetEditViewModel();

        await context.Updater.TryUpdateModelAsync(model, Prefix);

        var type = string.IsNullOrEmpty(model.AssetTypeId) ? null : await _typeManager.FindByIdAsync(model.AssetTypeId);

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
        asset.Location = await LocationAsync(model.Location, asset.Location, context);
        asset.Warranty = new AssetWarranty { StartDate = model.WarrantyStart, EndDate = model.WarrantyEnd, Provider = Blank(model.WarrantyProvider), Terms = asset.Warranty?.Terms };
        asset.Attributes = new Dictionary<string, string>(
            (type?.Attributes ?? []).Select(attribute => (attribute.Name, Value: model.AttributeValues?.GetValueOrDefault(attribute.Name))).Where(entry => !string.IsNullOrWhiteSpace(entry.Value)).Select(entry => KeyValuePair.Create(entry.Name, entry.Value.Trim())),
            StringComparer.OrdinalIgnoreCase);
        asset.Documents = DocumentsOf(model);

        // A vehicle's plate and VIN are kept with or without Fleet; booking, stock, capacity and fuel are Fleet's. Both are
        // for the business's own vehicles and equipment.
        if (HasVehicleDetails(type) && model.OwnerKind == AssetOwnerKind.Internal)
        {
            asset.Fleet ??= new AssetFleet();
            asset.Fleet.Plate = Blank(model.Plate);
            asset.Fleet.Vin = Blank(model.Vin);
        }

        if (_fleet && type is not null && _fleetCategories.Contains(type.Category) && model.OwnerKind == AssetOwnerKind.Internal)
        {
            asset.Fleet ??= new AssetFleet();
            asset.Fleet.Schedulable = model.Schedulable;
            asset.Fleet.CarriesStock = model.CarriesStock;
            asset.Fleet.Capacity = Blank(model.Capacity);
            asset.Fleet.FuelType = Blank(model.FuelType);
        }

        return Edit(asset, context);
    }

    private string LocationPrefix
        => string.IsNullOrEmpty(Prefix) ? nameof(AssetEditViewModel.Location) : $"{Prefix}.{nameof(AssetEditViewModel.Location)}";

    // The place is optional; one that is started has to be complete for its country, checked by the Addresses editor.
    private async Task<Address> LocationAsync(AddressEditorViewModel location, Address existing, UpdateEditorContext context)
    {
        if (location is null || !location.HasAnyValue())
        {
            return null;
        }

        var result = await _addressEditor.ValidateAsync(location, context.Updater.ModelState, LocationPrefix, _locationOptions);

        return KeepCoordinates(result.Address, existing);
    }

    /// <summary>
    /// The entered address, with the coordinates of the address it replaces when the place has not moved: a moved
    /// address loses its old coordinates.
    /// </summary>
    internal static Address KeepCoordinates(Address entered, Address existing)
    {
        if (entered is null)
        {
            return null;
        }

        var same = existing is not null &&
            string.Equals(existing.AddressLine1, entered.AddressLine1, StringComparison.OrdinalIgnoreCase) &&
            string.Equals(existing.AddressLine2, entered.AddressLine2, StringComparison.OrdinalIgnoreCase) &&
            string.Equals(existing.City, entered.City, StringComparison.OrdinalIgnoreCase) &&
            string.Equals(existing.PostalCode, entered.PostalCode, StringComparison.OrdinalIgnoreCase) &&
            string.Equals(existing.Country, entered.Country, StringComparison.OrdinalIgnoreCase);

        return new Address
        {
            Name = entered.Name,
            Company = entered.Company,
            AddressLine1 = entered.AddressLine1,
            AddressLine2 = entered.AddressLine2,
            Country = entered.Country,
            Region = entered.Region,
            County = entered.County,
            City = entered.City,
            District = entered.District,
            DependentLocality = entered.DependentLocality,
            SortingCode = entered.SortingCode,
            PostalCode = entered.PostalCode,
            Phone = entered.Phone,
            Latitude = same ? existing.Latitude : null,
            Longitude = same ? existing.Longitude : null,
            GeocodedUtc = same ? existing.GeocodedUtc : null,
            GeocodeSource = same ? existing.GeocodeSource : null,
        };
    }

    /// <summary>
    /// The documents' media paths: the media picker's items when the media library is on, the lines of the text box
    /// otherwise.
    /// </summary>
    internal static List<string> DocumentsOf(AssetEditViewModel model)
    {
        if (model.DocumentPaths is not null)
        {
            var items = string.IsNullOrWhiteSpace(model.DocumentPaths) ? [] : JsonSerializer.Deserialize<List<MediaItem>>(model.DocumentPaths, _mediaJson) ?? [];

            return [.. items.Where(item => !item.IsRemoved && !string.IsNullOrWhiteSpace(item.Path)).Select(item => item.Path.Trim()).Distinct(StringComparer.OrdinalIgnoreCase)];
        }

        return [.. (model.Documents ?? string.Empty).Split(['\r', '\n'], StringSplitOptions.RemoveEmptyEntries | StringSplitOptions.TrimEntries)];
    }

    // An item of Orchard Core's media picker, as it posts it.
    private sealed class MediaItem
    {
        public string Path { get; set; }

        [JsonPropertyName("isRemoved")]
        public bool IsRemoved { get; set; }
    }

    private bool HasVehicleDetails(AssetType type)
        => type is not null && (type.Category == AssetCategory.Vehicle || (_fleet && _fleetCategories.Contains(type.Category)));

    private static string Blank(string value)
        => string.IsNullOrWhiteSpace(value) ? null : value.Trim();
}
