using System.Globalization;
using System.Security.Claims;
using System.Text.Json;
using CrestApps.OrchardCore.Assets.Core.Services;
using CrestApps.OrchardCore.Assets.Fleet;
using CrestApps.OrchardCore.Assets.Models;
using CrestApps.OrchardCore.Assets.Services;
using CrestApps.OrchardCore.Assets.ViewModels;
using CrestApps.OrchardCore.Staff.Services;
using Microsoft.Extensions.AI;
using Microsoft.Extensions.DependencyInjection;
using OrchardCore.Security.Permissions;
using YesSql;
using Asset = CrestApps.OrchardCore.Assets.Models.Asset;

namespace CrestApps.OrchardCore.Assets.AI;

/// <summary>
/// Creates or changes an asset as the asset editor does: the asset's values fill the editor, the given fields replace
/// theirs, <see cref="AssetEditorRules"/> writes them back and the manager checks the asset before it is saved. A refused
/// save changes nothing. The editor's attribute values are a list of named values a generic record tool can't set, so
/// assets keep this tool.
/// </summary>
internal sealed class SaveAssetTool : AssetToolBase
{
    public const string ToolName = "saveAsset";

    private static readonly string[] _fields =
    [
        "type", "number", "name", "serialNumber", "manufacturer", "model", "status", "ownerKind", "ownerId", "parentAsset", "installDate",
        "location", "warranty", "attributes", "documents", "plate", "vin", "capacity", "fuelType", "schedulable", "carriesStock", "defaultDriverWorkerId",
    ];

    private static readonly JsonElement _schema = Schema("""
    {
      "type": "object",
      "properties": {
        "asset": { "type": "string", "description": "The ID or number (such as A-000123) of the asset to change, from listAssets. Leave it out to create an asset." },
        "type": { "type": "string", "description": "The asset type's ID or name. Needed for a new asset; listRecords with the assetType kind lists them." },
        "number": { "type": "string", "description": "The asset's number. Leave it out on a new asset to get the next one." },
        "name": { "type": "string", "description": "The asset's name. Needed for a new asset." },
        "serialNumber": { "type": "string", "description": "The serial number. Empty text clears it." },
        "manufacturer": { "type": "string", "description": "Who made it. Empty text clears it." },
        "model": { "type": "string", "description": "The model. Empty text clears it." },
        "status": { "type": "string", "enum": ["Active", "InService", "OutOfService", "Retired"], "description": "Its state." },
        "ownerKind": { "type": "string", "enum": ["Internal", "Customer", "Account", "Contact"], "description": "Who owns it: the business (Internal), a customer user, an account or a CRM contact." },
        "ownerId": { "type": "string", "description": "The owner's ID, for any owner but Internal." },
        "parentAsset": { "type": "string", "description": "The ID or number of the asset it is part of. Empty text clears it." },
        "installDate": { "type": "string", "description": "When it was installed, as yyyy-MM-dd. Empty text clears it." },
        "location": {
          "type": "object",
          "description": "Where it is. Only the parts given change; with no street, city and postal code it has no place.",
          "properties": {
            "addressLine1": { "type": "string" },
            "city": { "type": "string" },
            "region": { "type": "string" },
            "postalCode": { "type": "string" },
            "country": { "type": "string", "description": "The two-letter country code." }
          },
          "additionalProperties": false
        },
        "warranty": {
          "type": "object",
          "description": "The warranty. Only the parts given change; empty text clears one.",
          "properties": {
            "start": { "type": "string", "description": "As yyyy-MM-dd." },
            "end": { "type": "string", "description": "As yyyy-MM-dd." },
            "provider": { "type": "string" }
          },
          "additionalProperties": false
        },
        "attributes": { "type": "object", "description": "Values of the attributes its type has, by attribute name: text, a number, a date as yyyy-MM-dd, or Yes or No. Only the attributes given change; empty text clears one.", "additionalProperties": { "type": "string" } },
        "documents": { "type": "array", "items": { "type": "string" }, "description": "The paths of its documents in the media library; replaces the list." },
        "plate": { "type": "string", "description": "A vehicle's plate. Only for the business's own vehicles (and, with Fleet, its equipment and tools)." },
        "vin": { "type": "string", "description": "A vehicle's VIN. Only for the business's own vehicles (and, with Fleet, its equipment and tools)." },
        "capacity": { "type": "string", "description": "Fleet: what it carries or holds." },
        "fuelType": { "type": "string", "description": "Fleet: the fuel it takes." },
        "schedulable": { "type": "boolean", "description": "Fleet: whether it can be booked for visits, on its own calendar." },
        "carriesStock": { "type": "boolean", "description": "Fleet: whether it carries stock, as its own Inventory location." },
        "defaultDriverWorkerId": { "type": "string", "description": "Fleet: the staff member ID of who drives it by default. Empty text clears it." }
      },
      "additionalProperties": false
    }
    """);

    public override string Name => ToolName;

    public override string Description => "Creates or changes an asset: type, number, name, serial number, maker, model, status, owner, the asset it is part of, install date, place, warranty, attribute values, documents and, for the business's own vehicles and Fleet assets, plate, VIN, capacity, fuel, whether it can be booked or carries stock, and its default driver. Only the fields given change. Read the asset with getAsset first.";

    public override JsonElement JsonSchema => _schema;

    protected override Permission Permission => AssetsPermissions.ManageAssets;

    protected override async Task<object> InvokeAsync(AIFunctionArguments arguments, IServiceProvider services, ClaimsPrincipal user, CancellationToken cancellationToken)
    {
        var manager = services.GetRequiredService<AssetManager>();
        var key = AssetTools.Read(arguments, "asset");
        var isNew = key is null;
        var asset = isNew ? await manager.NewAsync(cancellationToken: cancellationToken) : await AssetTools.FindAsync(services, key, cancellationToken);

        if (asset is null)
        {
            return $"Nothing was saved: no asset has the ID or number '{key}'. Use listAssets to find it, or leave asset out to create one.";
        }

        if (!isNew && !_fields.Any(field => AssetTools.Has(arguments, field)))
        {
            return "Nothing was saved: give at least one field to change.";
        }

        var model = new AssetEditViewModel();

        AssetEditorRules.Fill(model, asset, isNew);

        if (await OverlayAsync(arguments, services, asset, model, cancellationToken) is { } refused)
        {
            return "Nothing was saved: " + refused;
        }

        var type = string.IsNullOrEmpty(model.AssetTypeId) ? null : await services.GetRequiredService<AssetTypeManager>().FindByIdAsync(model.AssetTypeId, cancellationToken);
        var fleet = services.GetServices<FleetFeature>().Any();

        if (CheckDetails(arguments, model, type, fleet) is { } misplaced)
        {
            return "Nothing was saved: " + misplaced;
        }

        if (AttributesProblem(arguments, model, type) is { } badAttribute)
        {
            return "Nothing was saved: " + badAttribute;
        }

        AssetEditorRules.Apply(asset, model, type, fleet);

        if (AssetTools.Has(arguments, "defaultDriverWorkerId") && await ApplyDriverAsync(arguments, services, asset, cancellationToken) is { } badDriver)
        {
            Forget(services, asset, isNew);

            return "Nothing was saved: " + badDriver;
        }

        var validation = await manager.ValidateAsync(asset, cancellationToken: cancellationToken);

        if (!validation.Succeeded)
        {
            Forget(services, asset, isNew);

            return "Nothing was saved: " + string.Join(" ", validation.Errors.Select(error => error.ErrorMessage));
        }

        if (isNew)
        {
            await manager.CreateAsync(asset, cancellationToken: cancellationToken);
        }
        else
        {
            await manager.UpdateAsync(asset, cancellationToken: cancellationToken);
        }

        await services.GetRequiredService<ISession>().SaveChangesAsync(cancellationToken);

        return AssetTools.Json(new
        {
            saved = true,
            created = isNew,
            id = asset.ItemId,
            number = asset.Number,
            name = asset.Name,
            type = type is null ? null : new { id = type.ItemId, name = type.Name, category = type.Category.ToString() },
            status = asset.Status.ToString(),
            owner = await AssetTools.OwnerAsync(services.GetRequiredService<AssetOwnerDirectory>(), asset, cancellationToken),
            parentAssetId = asset.ParentAssetId,
            attributes = asset.Attributes,
            fleet = asset.Fleet is null ? null : new
            {
                plate = asset.Fleet.Plate,
                vin = asset.Fleet.Vin,
                capacity = asset.Fleet.Capacity,
                fuelType = asset.Fleet.FuelType,
                schedulable = asset.Fleet.Schedulable,
                carriesStock = asset.Fleet.CarriesStock,
                defaultDriverWorkerId = asset.Fleet.DefaultDriverWorkerId,
            },
        });
    }

    private static async Task<string> OverlayAsync(AIFunctionArguments arguments, IServiceProvider services, Asset asset, AssetEditViewModel model, CancellationToken cancellationToken)
    {
        if (AssetTools.Has(arguments, "type"))
        {
            var typeKey = AssetTools.Read(arguments, "type");
            var type = await FindTypeAsync(services, typeKey, cancellationToken);

            if (type is null)
            {
                return $"no asset type has the ID or name '{typeKey}'. Use listRecords with the assetType kind to find it.";
            }

            model.AssetTypeId = type.ItemId;
        }

        foreach (var (name, set) in new (string, Action<string>)[]
        {
            ("number", value => model.Number = value),
            ("name", value => model.Name = value),
            ("serialNumber", value => model.SerialNumber = value),
            ("manufacturer", value => model.Manufacturer = value),
            ("model", value => model.Model = value),
            ("plate", value => model.Plate = value),
            ("vin", value => model.Vin = value),
            ("capacity", value => model.Capacity = value),
            ("fuelType", value => model.FuelType = value),
        })
        {
            if (AssetTools.Has(arguments, name))
            {
                set(AssetTools.Read(arguments, name));
            }
        }

        if (AssetTools.Has(arguments, "status"))
        {
            if (!AssetTools.TryReadEnum<AssetStatus>(arguments, "status", out var status))
            {
                return $"the status must be one of {string.Join(", ", Enum.GetNames<AssetStatus>())}.";
            }

            model.Status = status;
        }

        if (AssetTools.Has(arguments, "ownerKind") || AssetTools.Has(arguments, "ownerId"))
        {
            if (await OwnerAsync(arguments, services, model, cancellationToken) is { } badOwner)
            {
                return badOwner;
            }
        }

        if (AssetTools.Has(arguments, "parentAsset"))
        {
            var parentKey = AssetTools.Read(arguments, "parentAsset");

            if (parentKey is null)
            {
                model.ParentAssetId = null;
            }
            else
            {
                var parent = await AssetTools.FindAsync(services, parentKey, cancellationToken);

                if (parent is null)
                {
                    return $"no asset has the ID or number '{parentKey}' to put this asset in.";
                }

                model.ParentAssetId = parent.ItemId;
            }
        }

        if (AssetTools.Has(arguments, "installDate"))
        {
            if (!TryReadDay(AssetTools.Read(arguments, "installDate"), out var installDate))
            {
                return "the installDate must be written as yyyy-MM-dd.";
            }

            model.InstallDate = installDate;
        }

        if (AssetTools.Has(arguments, "location"))
        {
            if (!TryReadObject(arguments, "location", out var location))
            {
                return "the location must be an object with addressLine1, city, region, postalCode and country.";
            }

            model.AddressLine1 = Overlay(location, "addressLine1", model.AddressLine1);
            model.City = Overlay(location, "city", model.City);
            model.Region = Overlay(location, "region", model.Region);
            model.PostalCode = Overlay(location, "postalCode", model.PostalCode);
            model.Country = Overlay(location, "country", model.Country);
        }

        if (AssetTools.Has(arguments, "warranty"))
        {
            if (!TryReadObject(arguments, "warranty", out var warranty))
            {
                return "the warranty must be an object with start, end and provider.";
            }

            foreach (var (name, set) in new (string, Action<DateOnly?>)[] { ("start", value => model.WarrantyStart = value), ("end", value => model.WarrantyEnd = value) })
            {
                if (warranty.TryGetProperty(name, out _))
                {
                    if (!TryReadDay(Overlay(warranty, name, null), out var day))
                    {
                        return $"the warranty {name} must be written as yyyy-MM-dd.";
                    }

                    set(day);
                }
            }

            model.WarrantyProvider = Overlay(warranty, "provider", model.WarrantyProvider);
        }

        if (AssetTools.Has(arguments, "documents"))
        {
            var documents = arguments["documents"] is JsonElement element ? element : JsonSerializer.SerializeToElement(arguments["documents"]);

            if (documents.ValueKind != JsonValueKind.Array)
            {
                return "the documents must be a list of media library paths.";
            }

            model.Documents = string.Join(Environment.NewLine, documents.EnumerateArray().Select(item => item.ValueKind == JsonValueKind.String ? item.GetString()?.Trim() : null).Where(path => !string.IsNullOrEmpty(path)));
        }

        foreach (var (name, set) in new (string, Action<bool>)[] { ("schedulable", value => model.Schedulable = value), ("carriesStock", value => model.CarriesStock = value) })
        {
            if (AssetTools.Has(arguments, name))
            {
                if (!bool.TryParse(AssetTools.Read(arguments, name), out var value))
                {
                    return $"{name} must be true or false.";
                }

                set(value);
            }
        }

        return null;
    }

    private static async Task<string> OwnerAsync(AIFunctionArguments arguments, IServiceProvider services, AssetEditViewModel model, CancellationToken cancellationToken)
    {
        var kind = model.OwnerKind;

        if (AssetTools.Has(arguments, "ownerKind"))
        {
            if (!AssetTools.TryReadEnum(arguments, "ownerKind", out kind))
            {
                return $"the ownerKind must be one of {string.Join(", ", Enum.GetNames<AssetOwnerKind>())}.";
            }

            // Another kind of owner needs its own ID.
            if (kind != model.OwnerKind && !AssetTools.Has(arguments, "ownerId"))
            {
                model.OwnerId = null;
            }
        }

        if (AssetTools.Has(arguments, "ownerId"))
        {
            model.OwnerId = AssetTools.Read(arguments, "ownerId");
        }

        model.OwnerKind = kind;

        if (kind == AssetOwnerKind.Internal)
        {
            model.OwnerId = null;

            return null;
        }

        var owners = services.GetRequiredService<AssetOwnerDirectory>();

        if (!owners.Kinds.Contains(kind))
        {
            return $"an asset can't be owned by a {kind} on this site: the feature that keeps those records is off.";
        }

        if (model.OwnerId is null)
        {
            return $"give the ownerId of the {kind} who owns it.";
        }

        return await owners.GetNameAsync(kind, model.OwnerId, cancellationToken) is null
            ? $"no {kind} has the ID '{model.OwnerId}'."
            : null;
    }

    private static string CheckDetails(AIFunctionArguments arguments, AssetEditViewModel model, AssetType type, bool fleet)
    {
        var vehicle = AssetEditorRules.HasVehicleDetails(type, fleet) && model.OwnerKind == AssetOwnerKind.Internal;
        var fleetDetails = AssetEditorRules.HasFleetDetails(type, fleet) && model.OwnerKind == AssetOwnerKind.Internal;

        if (!vehicle && (AssetTools.Has(arguments, "plate") || AssetTools.Has(arguments, "vin")))
        {
            return "a plate and VIN are kept only for the business's own vehicles (and, with Fleet, its equipment and tools).";
        }

        if (!fleetDetails && new[] { "capacity", "fuelType", "schedulable", "carriesStock" }.Any(name => AssetTools.Has(arguments, name)))
        {
            return fleet
                ? "capacity, fuel, booking and stock are kept only for the business's own vehicles, equipment and tools."
                : "capacity, fuel, booking and stock need the Fleet feature.";
        }

        return null;
    }

    private static string AttributesProblem(AIFunctionArguments arguments, AssetEditViewModel model, AssetType type)
    {
        if (!AssetTools.Has(arguments, "attributes"))
        {
            return null;
        }

        if (!TryReadObject(arguments, "attributes", out var attributes))
        {
            return "the attributes must be an object of attribute names and values.";
        }

        if (type is null)
        {
            return "choose the asset's type before its attributes.";
        }

        foreach (var property in attributes.EnumerateObject())
        {
            var attribute = type.Attributes.FirstOrDefault(item => string.Equals(item.Name, property.Name, StringComparison.OrdinalIgnoreCase));

            if (attribute is null)
            {
                return $"the type {type.Name} has no attribute '{property.Name}'. Its attributes are {(type.Attributes.Count == 0 ? "none" : string.Join(", ", type.Attributes.Select(item => item.Name)))}.";
            }

            var text = property.Value.ValueKind switch
            {
                JsonValueKind.String => property.Value.GetString()?.Trim(),
                JsonValueKind.Null or JsonValueKind.Undefined => null,
                JsonValueKind.True => "Yes",
                JsonValueKind.False => "No",
                _ => property.Value.ToString(),
            };

            var normalized = string.IsNullOrEmpty(text) ? null : Normalize(attribute.Kind, text);

            if (!string.IsNullOrEmpty(text) && normalized is null)
            {
                return $"the attribute {attribute.Name} takes {Expected(attribute.Kind)}.";
            }

            model.AttributeValues[attribute.Name] = normalized;
        }

        return null;
    }

    // The values the editor's inputs post: a number, a date as yyyy-MM-dd, or Yes or No.
    private static string Normalize(AssetAttributeKind kind, string text)
        => kind switch
        {
            AssetAttributeKind.Number => decimal.TryParse(text, NumberStyles.Number | NumberStyles.AllowExponent, CultureInfo.InvariantCulture, out var number) ? number.ToString(CultureInfo.InvariantCulture) : null,
            AssetAttributeKind.Date => TryReadDay(text, out var day) && day is not null ? day.Value.ToString("yyyy-MM-dd", CultureInfo.InvariantCulture) : null,
            AssetAttributeKind.YesNo => text.ToLowerInvariant() switch
            {
                "yes" or "true" => "Yes",
                "no" or "false" => "No",
                _ => null,
            },
            _ => text,
        };

    private static string Expected(AssetAttributeKind kind)
        => kind switch
        {
            AssetAttributeKind.Number => "a number",
            AssetAttributeKind.Date => "a date written as yyyy-MM-dd",
            AssetAttributeKind.YesNo => "Yes or No",
            _ => "text",
        };

    private static async Task<string> ApplyDriverAsync(AIFunctionArguments arguments, IServiceProvider services, Asset asset, CancellationToken cancellationToken)
    {
        var workerId = AssetTools.Read(arguments, "defaultDriverWorkerId");

        if (asset.Fleet is null)
        {
            return "only the business's own vehicles, equipment and tools have a default driver.";
        }

        if (workerId is not null)
        {
            var staff = services.GetService<IStaffMemberManager>();

            if (staff is null)
            {
                return "a default driver needs the Staff feature.";
            }

            if (await staff.FindByIdAsync(workerId, cancellationToken) is null)
            {
                return $"no staff member has the ID '{workerId}'.";
            }
        }

        AssetEditorRules.ApplyDefaultDriver(asset, workerId);

        return null;
    }

    private static async Task<AssetType> FindTypeAsync(IServiceProvider services, string key, CancellationToken cancellationToken)
    {
        if (key is null)
        {
            return null;
        }

        var types = services.GetRequiredService<AssetTypeManager>();

        return await types.FindByIdAsync(key, cancellationToken)
            ?? (await types.GetAllAsync(cancellationToken)).FirstOrDefault(type => string.Equals(type.Name, key, StringComparison.OrdinalIgnoreCase));
    }

    // A changed asset the store handed out is not kept by the session's end of request when the save is refused.
    private static void Forget(IServiceProvider services, Asset asset, bool isNew)
    {
        if (!isNew)
        {
            services.GetRequiredService<ISession>().Detach(asset, AssetsConstants.CollectionName);
        }
    }

    private static bool TryReadObject(AIFunctionArguments arguments, string name, out JsonElement value)
    {
        value = arguments[name] is JsonElement element ? element : JsonSerializer.SerializeToElement(arguments[name]);

        return value.ValueKind == JsonValueKind.Object;
    }

    private static bool TryReadDay(string text, out DateOnly? day)
    {
        day = null;

        if (string.IsNullOrWhiteSpace(text))
        {
            return true;
        }

        if (DateOnly.TryParseExact(text.Trim(), "yyyy-MM-dd", CultureInfo.InvariantCulture, DateTimeStyles.None, out var value))
        {
            day = value;

            return true;
        }

        return false;
    }

    private static string Overlay(JsonElement value, string name, string current)
    {
        if (!value.TryGetProperty(name, out var property))
        {
            return current;
        }

        var text = property.ValueKind == JsonValueKind.String ? property.GetString() : property.ValueKind is JsonValueKind.Null or JsonValueKind.Undefined ? null : property.ToString();

        return string.IsNullOrWhiteSpace(text) ? null : text.Trim();
    }
}
