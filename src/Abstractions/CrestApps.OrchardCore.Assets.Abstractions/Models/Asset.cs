using CrestApps.Core.Models;
using CrestApps.OrchardCore.Addresses.Models;

namespace CrestApps.OrchardCore.Assets.Models;

/// <summary>
/// Who owns an asset.
/// </summary>
public enum AssetOwnerKind
{
    /// <summary>
    /// The business itself, such as its vans and tools.
    /// </summary>
    Internal,

    /// <summary>
    /// A customer who signs in: their installed base. The owner id is a user id (party kind <c>User</c>), not a
    /// Customers module record id; the stored name is kept so existing assets stay readable.
    /// </summary>
    Customer,

    /// <summary>
    /// A CRM account: a company or household customer.
    /// </summary>
    Account,

    /// <summary>
    /// A CRM contact.
    /// </summary>
    Contact,
}

/// <summary>
/// The state of an asset.
/// </summary>
public enum AssetStatus
{
    /// <summary>
    /// In use.
    /// </summary>
    Active,

    /// <summary>
    /// Being serviced.
    /// </summary>
    InService,

    /// <summary>
    /// Out of service.
    /// </summary>
    OutOfService,

    /// <summary>
    /// No longer used.
    /// </summary>
    Retired,
}

/// <summary>
/// A warranty.
/// </summary>
public sealed class AssetWarranty
{
    /// <summary>
    /// Gets or sets the first day.
    /// </summary>
    public DateOnly? StartDate { get; set; }

    /// <summary>
    /// Gets or sets the last day.
    /// </summary>
    public DateOnly? EndDate { get; set; }

    /// <summary>
    /// Gets or sets who gives it.
    /// </summary>
    public string Provider { get; set; }

    /// <summary>
    /// Gets or sets its terms.
    /// </summary>
    public string Terms { get; set; }

    /// <summary>
    /// Tells whether the warranty covers a day.
    /// </summary>
    /// <param name="date">The day.</param>
    /// <returns><see langword="true"/> when it does.</returns>
    public bool Covers(DateOnly date) => (StartDate is null || StartDate <= date) && EndDate is not null && date <= EndDate;
}

/// <summary>
/// What the Fleet feature keeps about a vehicle, equipment or tool the business owns.
/// </summary>
public sealed class AssetFleet
{
    /// <summary>
    /// Gets or sets a value indicating whether it is booked for visits, with its own Equipment calendar that refuses double-booking.
    /// </summary>
    public bool Schedulable { get; set; }

    /// <summary>
    /// Gets or sets its Equipment calendar.
    /// </summary>
    public string CalendarId { get; set; }

    /// <summary>
    /// Gets or sets the registration plate.
    /// </summary>
    public string Plate { get; set; }

    /// <summary>
    /// Gets or sets the vehicle identification number.
    /// </summary>
    public string Vin { get; set; }

    /// <summary>
    /// Gets or sets what it carries, such as 2 people and 800 kg.
    /// </summary>
    public string Capacity { get; set; }

    /// <summary>
    /// Gets or sets the fuel type.
    /// </summary>
    public string FuelType { get; set; }

    /// <summary>
    /// Gets or sets where it is kept overnight.
    /// </summary>
    public Address HomeBase { get; set; }

    /// <summary>
    /// Gets or sets the worker who drives it by default.
    /// </summary>
    public string DefaultDriverWorkerId { get; set; }

    /// <summary>
    /// Gets or sets a value indicating whether it carries stock, kept at its own Inventory location.
    /// </summary>
    public bool CarriesStock { get; set; }

    /// <summary>
    /// Gets or sets its Inventory location.
    /// </summary>
    public string StockLocationId { get; set; }
}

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
    /// Gets or sets the warranty end date a notice was sent for, so each end date is noticed once.
    /// </summary>
    public DateOnly? WarrantyNoticeSentFor { get; set; }

    /// <summary>
    /// Gets or sets when it was created.
    /// </summary>
    public DateTime CreatedUtc { get; set; }

    /// <summary>
    /// Gets or sets when it was last changed.
    /// </summary>
    public DateTime? ModifiedUtc { get; set; }
}

/// <summary>
/// Where a configuration item is in its life.
/// </summary>
public enum AssetLifecycleState
{
    /// <summary>
    /// Bought, not yet received.
    /// </summary>
    Ordered,

    /// <summary>
    /// Received and waiting to be used.
    /// </summary>
    InStock,

    /// <summary>
    /// In use.
    /// </summary>
    Deployed,

    /// <summary>
    /// Away for repair.
    /// </summary>
    InRepair,

    /// <summary>
    /// No longer used, still owned.
    /// </summary>
    Retired,

    /// <summary>
    /// Sold, scrapped or given away.
    /// </summary>
    Disposed,
}

/// <summary>
/// A key another system knows an asset by.
/// </summary>
public sealed class AssetExternalKey
{
    /// <summary>
    /// Gets or sets the system, such as the name of a discovery source.
    /// </summary>
    public string Source { get; set; }

    /// <summary>
    /// Gets or sets the asset's key in that system.
    /// </summary>
    public string Key { get; set; }
}

/// <summary>
/// The names of the asset fields discovery may write and a person may keep by hand (<see cref="Asset.ManualFields"/>).
/// An attribute of the asset's type is named <c>Attribute:</c> and its name.
/// </summary>
public static class AssetFields
{
    /// <summary>
    /// The name.
    /// </summary>
    public const string Name = nameof(Asset.Name);

    /// <summary>
    /// The serial number.
    /// </summary>
    public const string SerialNumber = nameof(Asset.SerialNumber);

    /// <summary>
    /// The manufacturer.
    /// </summary>
    public const string Manufacturer = nameof(Asset.Manufacturer);

    /// <summary>
    /// The model.
    /// </summary>
    public const string Model = nameof(Asset.Model);

    /// <summary>
    /// The state.
    /// </summary>
    public const string Status = nameof(Asset.Status);

    /// <summary>
    /// The life cycle state.
    /// </summary>
    public const string LifecycleState = nameof(Asset.LifecycleState);

    /// <summary>
    /// The owner (kind and id together).
    /// </summary>
    public const string Owner = "Owner";

    /// <summary>
    /// The prefix of an attribute's field name.
    /// </summary>
    public const string AttributePrefix = "Attribute:";

    /// <summary>
    /// Gets the fields that aren't attributes.
    /// </summary>
    public static IReadOnlyList<string> Standard { get; } = [Name, SerialNumber, Manufacturer, Model, Status, LifecycleState, Owner];

    /// <summary>
    /// Gets the field name of an attribute.
    /// </summary>
    /// <param name="attribute">The attribute's name.</param>
    /// <returns>The field name.</returns>
    public static string Attribute(string attribute)
        => AttributePrefix + attribute;

    /// <summary>
    /// Returns whether a field is kept by hand on an asset.
    /// </summary>
    /// <param name="asset">The asset.</param>
    /// <param name="field">The field.</param>
    /// <returns><see langword="true"/> when a person set it.</returns>
    public static bool IsManual(Asset asset, string field)
        => asset?.ManualFields?.Contains(field, StringComparer.OrdinalIgnoreCase) == true;

    /// <summary>
    /// Copies the fields discovery may write, to compare after an edit with <see cref="MarkChanged"/>.
    /// </summary>
    /// <param name="asset">The asset.</param>
    /// <returns>The copy.</returns>
    public static Asset Snapshot(Asset asset)
    {
        ArgumentNullException.ThrowIfNull(asset);

        return new Asset
        {
            Name = asset.Name,
            SerialNumber = asset.SerialNumber,
            Manufacturer = asset.Manufacturer,
            Model = asset.Model,
            Status = asset.Status,
            LifecycleState = asset.LifecycleState,
            OwnerKind = asset.OwnerKind,
            OwnerId = asset.OwnerId,
            Attributes = new Dictionary<string, string>(asset.Attributes ?? [], StringComparer.OrdinalIgnoreCase),
        };
    }

    /// <summary>
    /// Marks the fields a person changed as kept by hand, comparing the asset before and after the edit. Only an asset
    /// another system keeps (one with external keys) needs it; for others it changes nothing.
    /// </summary>
    /// <param name="before">A copy of the asset before the edit.</param>
    /// <param name="after">The edited asset.</param>
    /// <returns>The fields marked.</returns>
    public static IReadOnlyList<string> MarkChanged(Asset before, Asset after)
    {
        ArgumentNullException.ThrowIfNull(before);
        ArgumentNullException.ThrowIfNull(after);

        if (after.ExternalKeys is not { Count: > 0 })
        {
            return [];
        }

        var changed = new List<string>();

        void Check(string field, object first, object second)
        {
            if (!Equals(first, second) && !IsManual(after, field))
            {
                changed.Add(field);
            }
        }

        Check(Name, before.Name, after.Name);
        Check(SerialNumber, before.SerialNumber, after.SerialNumber);
        Check(Manufacturer, before.Manufacturer, after.Manufacturer);
        Check(Model, before.Model, after.Model);
        Check(Status, before.Status, after.Status);
        Check(LifecycleState, before.LifecycleState, after.LifecycleState);
        Check(Owner, $"{before.OwnerKind}:{before.OwnerId}", $"{after.OwnerKind}:{after.OwnerId}");

        var beforeNames = before.Attributes?.Keys ?? Enumerable.Empty<string>();
        var afterNames = after.Attributes?.Keys ?? Enumerable.Empty<string>();

        foreach (var name in beforeNames.Union(afterNames, StringComparer.OrdinalIgnoreCase))
        {
            Check(Attribute(name), before.Attributes?.GetValueOrDefault(name), after.Attributes?.GetValueOrDefault(name));
        }

        after.ManualFields ??= [];
        after.ManualFields.AddRange(changed);

        return changed;
    }
}
