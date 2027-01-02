namespace CrestApps.OrchardCore.Assets.Models;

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
