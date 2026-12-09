using System.Security.Claims;
using System.Text.Json;
using CrestApps.OrchardCore.Assets.Core.Services;
using CrestApps.OrchardCore.Assets.Models;
using CrestApps.OrchardCore.Assets.Services;
using CrestApps.OrchardCore.Assets.ViewModels;
using Microsoft.Extensions.AI;
using Microsoft.Extensions.DependencyInjection;
using OrchardCore.Security.Permissions;
using YesSql;

namespace CrestApps.OrchardCore.Assets.AI;

/// <summary>
/// Creates or changes an asset type as the Asset Types page does: the type's values fill the editor, the given fields
/// replace theirs, <see cref="AssetTypeEditorRules"/> writes them back and the manager checks the type before it is saved.
/// It is an exception to "no dedicated CRUD for setup records": the page's editor is a view model with lists of attribute
/// and meter rows, not a display driver of the type, so the <c>assetType</c> record kind can't be written.
/// </summary>
internal sealed class SaveAssetTypeTool : AssetToolBase
{
    public const string ToolName = "saveAssetType";

    private static readonly JsonElement _schema = Schema("""
    {
      "type": "object",
      "properties": {
        "id": { "type": "string", "description": "The ID of the asset type to change, from listRecords with the assetType kind. Leave it out to create a type." },
        "name": { "type": "string", "description": "The type's name, such as Furnace or Van. Needed for a new type." },
        "category": { "type": "string", "enum": ["Equipment", "Vehicle", "Tool", "CustomerUnit", "Component", "Facility"], "description": "What kind of thing it is." },
        "description": { "type": "string", "description": "A description. Empty text clears it." },
        "attributes": {
          "type": "array",
          "description": "The values its assets record; replaces the list. Values already recorded for an attribute left out are dropped when an asset is next saved.",
          "items": {
            "type": "object",
            "properties": {
              "name": { "type": "string" },
              "kind": { "type": "string", "enum": ["Text", "Number", "Date", "YesNo"] }
            },
            "required": ["name"],
            "additionalProperties": false
          }
        },
        "meters": {
          "type": "array",
          "description": "The meters its assets are read on; replaces the list.",
          "items": {
            "type": "object",
            "properties": {
              "name": { "type": "string", "description": "Such as Hours run." },
              "unit": { "type": "string", "description": "Such as h or km." },
              "cumulative": { "type": "boolean", "description": "Whether it only goes up, as an odometer does. Defaults to true." }
            },
            "required": ["name"],
            "additionalProperties": false
          }
        }
      },
      "additionalProperties": false
    }
    """);

    private static readonly string[] _fields = ["name", "category", "description", "attributes", "meters"];

    public override string Name => ToolName;

    public override string Description => "Creates or changes an asset type: name, category, description, the attributes its assets record (name and kind) and the meters they are read on (name, unit, cumulative). Only the fields given change; attributes and meters replace their lists.";

    public override JsonElement JsonSchema => _schema;

    protected override Permission Permission => AssetsPermissions.ManageAssets;

    protected override async Task<object> InvokeAsync(AIFunctionArguments arguments, IServiceProvider services, ClaimsPrincipal user, CancellationToken cancellationToken)
    {
        var manager = services.GetRequiredService<AssetTypeManager>();
        var id = AssetTools.Read(arguments, "id");
        var isNew = id is null;
        var type = isNew ? await manager.NewAsync(cancellationToken: cancellationToken) : await manager.FindByIdAsync(id, cancellationToken);

        if (type is null)
        {
            return $"Nothing was saved: no asset type has the ID '{id}'. Use listRecords with the assetType kind to find it, or leave id out to create one.";
        }

        if (!_fields.Any(field => AssetTools.Has(arguments, field)))
        {
            return "Nothing was saved: give at least one field to set.";
        }

        var form = AssetTypeEditorRules.Fill(type, id);

        if (AssetTools.Has(arguments, "name"))
        {
            form.Name = AssetTools.Read(arguments, "name");
        }

        if (AssetTools.Has(arguments, "category"))
        {
            if (!AssetTools.TryReadEnum<AssetCategory>(arguments, "category", out var category))
            {
                return $"Nothing was saved: the category must be one of {string.Join(", ", Enum.GetNames<AssetCategory>())}.";
            }

            form.Category = category;
        }

        if (AssetTools.Has(arguments, "description"))
        {
            form.Description = AssetTools.Read(arguments, "description");
        }

        if (AssetTools.Has(arguments, "attributes"))
        {
            if (ReadRows(arguments, "attributes") is not { } rows)
            {
                return "Nothing was saved: the attributes must be a list of objects with a name and a kind.";
            }

            var attributes = new List<AssetAttributeEditModel>();

            foreach (var row in rows)
            {
                var kind = AssetAttributeKind.Text;

                if (row.TryGetProperty("kind", out var kindValue) && kindValue.ValueKind == JsonValueKind.String &&
                    !(Enum.TryParse(kindValue.GetString(), ignoreCase: true, out kind) && Enum.IsDefined(kind) && !int.TryParse(kindValue.GetString(), out _)))
                {
                    return $"Nothing was saved: an attribute's kind must be one of {string.Join(", ", Enum.GetNames<AssetAttributeKind>())}.";
                }

                attributes.Add(new AssetAttributeEditModel { Name = Text(row, "name"), Kind = kind });
            }

            form.Attributes = attributes;
        }

        if (AssetTools.Has(arguments, "meters"))
        {
            if (ReadRows(arguments, "meters") is not { } rows)
            {
                return "Nothing was saved: the meters must be a list of objects with a name, a unit and whether they are cumulative.";
            }

            form.Meters = [.. rows.Select(row => new MeterEditModel
            {
                Name = Text(row, "name"),
                Unit = Text(row, "unit"),
                Cumulative = !row.TryGetProperty("cumulative", out var cumulative) || cumulative.ValueKind != JsonValueKind.False,
            })];
        }

        AssetTypeEditorRules.Apply(type, form);

        var validation = await manager.ValidateAsync(type, cancellationToken: cancellationToken);

        if (!validation.Succeeded)
        {
            if (!isNew)
            {
                services.GetRequiredService<ISession>().Detach(type, AssetsConstants.CollectionName);
            }

            return "Nothing was saved: " + string.Join(" ", validation.Errors.Select(error => error.ErrorMessage).Distinct(StringComparer.Ordinal));
        }

        if (isNew)
        {
            await manager.CreateAsync(type, cancellationToken: cancellationToken);
        }
        else
        {
            await manager.UpdateAsync(type, cancellationToken: cancellationToken);
        }

        await services.GetRequiredService<ISession>().SaveChangesAsync(cancellationToken);

        return AssetTools.Json(new
        {
            saved = true,
            created = isNew,
            id = type.ItemId,
            name = type.Name,
            category = type.Category.ToString(),
            description = type.Description,
            attributes = type.Attributes.Select(attribute => new { name = attribute.Name, kind = attribute.Kind.ToString() }).ToList(),
            meters = type.Meters.Select(meter => new { name = meter.Name, unit = meter.Unit, cumulative = meter.Cumulative }).ToList(),
        });
    }

    private static List<JsonElement> ReadRows(AIFunctionArguments arguments, string name)
    {
        var value = arguments[name] is JsonElement element ? element : JsonSerializer.SerializeToElement(arguments[name]);

        if (value.ValueKind != JsonValueKind.Array || value.EnumerateArray().Any(row => row.ValueKind != JsonValueKind.Object))
        {
            return null;
        }

        return [.. value.EnumerateArray()];
    }

    private static string Text(JsonElement row, string name)
        => row.TryGetProperty(name, out var value) && value.ValueKind == JsonValueKind.String && !string.IsNullOrWhiteSpace(value.GetString()) ? value.GetString().Trim() : null;
}
