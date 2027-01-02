using CrestApps.Core.Models;
using CrestApps.OrchardCore.Addresses.Models;

namespace CrestApps.OrchardCore.Assets.Models;

/// <summary>
/// A piece of equipment, a vehicle, a tool or a unit installed at a customer.
/// </summary>
public sealed class Asset : CatalogItem
{
    /// <summary>
    /// Gets or sets the asset number, such as A-00042.
    /// </summary>
    public string Number { get; set; }

    /// <summary>
    /// Gets or sets the name.
    /// </summary>
    public string Name { get; set; }

    /// <summary>
    /// Gets or sets the type.
    /// </summary>
    public string AssetTypeId { get; set; }

    /// <summary>
    /// Gets or sets the product it is, or <see langword="null"/>.
    /// </summary>
    public string ProductId { get; set; }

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
    /// Gets or sets who owns it.
    /// </summary>
    public AssetOwnerKind OwnerKind { get; set; }

    /// <summary>
    /// Gets or sets the customer (a user id), account (a content item id) or CRM contact (a content item id) that owns it;
    /// <see cref="AssetOwners.ToParty(Asset)"/> reads it as a party.
    /// </summary>
    public string OwnerId { get; set; }

    /// <summary>
    /// Gets or sets where it is, with coordinates once geocoded.
    /// </summary>
    public Address Location { get; set; }

    /// <summary>
    /// Gets or sets the asset it is part of or installed in.
    /// </summary>
    public string ParentAssetId { get; set; }

    /// <summary>
    /// Gets or sets the state.
    /// </summary>
    public AssetStatus Status { get; set; }

    /// <summary>
    /// Gets or sets when it was installed.
    /// </summary>
    public DateOnly? InstallDate { get; set; }

    /// <summary>
    /// Gets or sets the warranty.
    /// </summary>
    public AssetWarranty Warranty { get; set; } = new();

    /// <summary>
    /// Gets or sets the values of its type's attributes, by name.
    /// </summary>
    public Dictionary<string, string> Attributes { get; set; } = new(StringComparer.OrdinalIgnoreCase);

    /// <summary>
    /// Gets or sets the paths of its documents in the media library.
    /// </summary>
    public List<string> Documents { get; set; } = [];

    /// <summary>
    /// Gets or sets its fleet data, for vehicles, equipment and tools the business owns.
    /// </summary>
    public AssetFleet Fleet { get; set; }

    /// <summary>
    /// Gets or sets where it is in its life as a configuration item, from ordered to disposed, or
    /// <see langword="null"/> for an asset that never had one.
    /// </summary>
    public AssetLifecycleState? LifecycleState { get; set; }

    /// <summary>
    /// Gets or sets the keys other systems know it by, such as a monitoring tool's device id. Each source and key names
    /// one asset of the tenant.
    /// </summary>
    public List<AssetExternalKey> ExternalKeys { get; set; } = [];

    /// <summary>
    /// Gets or sets the fields a person set by hand (see <see cref="AssetFields"/>), which discovery never overwrites.
    /// </summary>
    public List<string> ManualFields { get; set; } = [];

    /// <summary>
    /// Gets or sets when it was created.
    /// </summary>
    public DateTime CreatedUtc { get; set; }

    /// <summary>
    /// Gets or sets when it was last changed.
    /// </summary>
    public DateTime? ModifiedUtc { get; set; }
}
