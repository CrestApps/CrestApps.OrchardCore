using System.Text.Json;
using System.Text.Json.Nodes;
using CrestApps.Core.AI.Extensions;
using Microsoft.Extensions.AI;
using Microsoft.Extensions.DependencyInjection;
using OrchardCore.ContentManagement.Metadata;
using OrchardCore.ContentManagement.Metadata.Models;
using OrchardCore.ContentManagement.Metadata.Settings;
using OrchardCore.ContentTypes;

namespace CrestApps.OrchardCore.AI.Agent.ContentTypes;

/// <summary>
/// Creates a content type with its parts and fields, or adds parts and fields to one, in one call. It can be used right
/// away, unlike a type imported from a recipe, which exists only after the turn.
/// </summary>
public sealed class SaveContentTypeTool : AIFunction
{
    /// <summary>
    /// The name of the tool.
    /// </summary>
    public const string TheName = "saveContentType";

    // The shapes every page has. A template such as MenuItem__Price is one of the navigation.
    private static readonly HashSet<string> _shapeNames = new(StringComparer.OrdinalIgnoreCase)
    {
        "Layout",
        "Content",
        "Widget",
        "Menu",
        "MenuItem",
        "MenuItemLink",
        "Zone",
    };

    private static readonly JsonElement _jsonSchema = JsonSerializer.Deserialize<JsonElement>(
    """
    {
      "type": "object",
      "properties": {
        "name": {
          "type": "string",
          "description": "The technical name of the content type, for example Drink. Letters and digits only. A type by this name is changed; otherwise it is created."
        },
        "displayName": {
          "type": "string",
          "description": "The display name, for example Drink. Required for a new content type."
        },
        "description": {
          "type": "string",
          "description": "The description of the content type."
        },
        "stereotype": {
          "type": "string",
          "description": "Widget for a type that is only used as a widget in a Flow part. Leave it out for pages and other items."
        },
        "creatable": {
          "type": "boolean",
          "description": "Whether people can create items from the admin's New menu. A new type is, unless it has a stereotype."
        },
        "listable": {
          "type": "boolean",
          "description": "Whether its items are in the admin's content list. A new type's are, unless it has a stereotype."
        },
        "draftable": {
          "type": "boolean",
          "description": "Whether its items can have a draft. A new type's can."
        },
        "versionable": {
          "type": "boolean",
          "description": "Whether its items keep their versions. A new type's do."
        },
        "securable": {
          "type": "boolean",
          "description": "Whether roles can have permissions for this type alone. A new type can."
        },
        "parts": {
          "type": "array",
          "description": "The content parts to attach or change, in order. A page with an address of its own needs TitlePart and AutoroutePart. FlowPart takes widgets, HtmlBodyPart takes HTML, BagPart holds items that belong to this one, and ListPart lists items that have pages of their own. ListPart goes on a type made for that list, such as EventList, never on Page: every item of the type gets the list.",
          "items": {
            "type": "object",
            "properties": {
              "part": {
                "type": "string",
                "description": "The name of the part, for example AutoroutePart."
              },
              "name": {
                "type": "string",
                "description": "For a reusable part such as BagPart attached under a name of its own, for example Drinks."
              },
              "displayName": {
                "type": "string",
                "description": "The display name of a part with a name of its own."
              },
              "settings": {
                "type": "object",
                "description": "The settings, keyed by settings class name, for example {\"BagPartSettings\": {\"ContainedContentTypes\": [\"Drink\"]}} or {\"ListPartSettings\": {\"ContainedContentTypes\": [\"Event\"], \"PageSize\": 10}}."
              },
              "onEveryItem": {
                "type": "boolean",
                "description": "Only for ListPart on a type that has several items, such as Page: true when the user wants a list on every one of them."
              }
            },
            "required": ["part"]
          }
        },
        "fields": {
          "type": "array",
          "description": "The fields of the content type itself to add or change, in order.",
          "items": {
            "type": "object",
            "properties": {
              "name": {
                "type": "string",
                "description": "The technical name, for example Price. Items hold its value under the content type's name: {\"Drink\": {\"Price\": {\"Value\": 4.5}}}."
              },
              "displayName": {
                "type": "string",
                "description": "The display name. The name is used when it is left out."
              },
              "fieldType": {
                "type": "string",
                "description": "The field type of a new field, for example TextField, HtmlField, NumericField, DateTimeField, DateField, MediaField, LinkField or BooleanField. A date is a DateTimeField, or a DateField without a time, and a price is a NumericField: never a TextField."
              },
              "editor": {
                "type": "string",
                "description": "The editor to use, for example TextArea for a TextField with several lines."
              },
              "settings": {
                "type": "object",
                "description": "The settings, keyed by settings class name. A NumericField takes {\"NumericFieldSettings\": {\"Scale\": 2}} for prices and Scale 0 for whole numbers."
              },
              "keepAsText": {
                "type": "boolean",
                "description": "Only for a TextField named like a date or a price: true when its values aren't always one, such as Every Friday or Market price."
              }
            },
            "required": ["name"]
          }
        }
      },
      "required": [
        "name"
      ],
      "additionalProperties": false
    }
    """);

    /// <inheritdoc/>
    public override string Name => TheName;

    /// <inheritdoc/>
    public override string Description => "Creates a content type with all its parts and fields in one call, or adds to and changes an existing one. The type can be used at once, so items of it can be created in the same turn. Only what is given is changed: parts and fields left out stay as they are. Use it instead of a recipe.";

    /// <inheritdoc/>
    public override JsonElement JsonSchema => _jsonSchema;

    /// <inheritdoc/>
    public override IReadOnlyDictionary<string, object> AdditionalProperties { get; } = new Dictionary<string, object>()
    {
        ["Strict"] = false,
    };

    /// <inheritdoc/>
    protected override async ValueTask<object> InvokeCoreAsync(AIFunctionArguments arguments, CancellationToken cancellationToken)
    {
        ArgumentNullException.ThrowIfNull(arguments);
        ArgumentNullException.ThrowIfNull(arguments.Services);

        var services = arguments.Services;

        if (!arguments.TryGetFirstString("name", out var name))
        {
            return "The name argument is required.";
        }

        name = name.Trim();

        // Everything that can be checked is checked first, so a mistake doesn't leave half a content type behind.
        if (!TryReadObjects(arguments, "parts", "part", out var parts) || !TryReadObjects(arguments, "fields", "name", out var fields))
        {
            return "Nothing was changed: parts must be a list of objects with a part, and fields a list of objects with a name.";
        }

        var contentDefinitionManager = services.GetRequiredService<IContentDefinitionManager>();
        var contentDefinitionService = services.GetRequiredService<IContentDefinitionService>();
        var definition = await contentDefinitionManager.LoadTypeDefinitionAsync(name);
        var isNew = definition is null;

        arguments.TryGetFirstString("displayName", out var displayName);

        if (isNew)
        {
            if (ContentDefinitionToolArguments.ValidateTechnicalName(name, true) is { } nameError)
            {
                return $"Nothing was changed: {nameError}";
            }

            if (_shapeNames.Contains(name))
            {
                return $"Nothing was changed: '{name}' is the name of a part of every page in Orchard Core, such as the navigation, so templates for this type would be mistaken for templates of that part. Name the type after what its items are, such as Drink or Dish.";
            }

            if (string.IsNullOrWhiteSpace(displayName))
            {
                return $"Nothing was changed: there is no content type named '{name}'. Give a displayName to create it.";
            }

            if (await contentDefinitionManager.LoadPartDefinitionAsync(name) is not null)
            {
                return $"Nothing was changed: a content part is already named '{name}'. Give the content type another name.";
            }
        }

        if (await TextFieldReview.FindProblemAsync(contentDefinitionManager, name, fields) is { } fieldProblem)
        {
            return fieldProblem;
        }

        var missingParts = new List<string>();

        foreach (var part in parts)
        {
            var partName = GetString(part, "part");

            if (await contentDefinitionManager.LoadPartDefinitionAsync(partName) is null)
            {
                missingParts.Add(partName);
            }
        }

        if (missingParts.Count > 0)
        {
            return $"Nothing was changed: there is no content part named {string.Join(", ", missingParts)}. The feature that has it may be off, such as OrchardCore.Autoroute, OrchardCore.Flows, OrchardCore.Html or OrchardCore.Lists. listContentPartsDefinitions lists the parts.";
        }

        if (isNew)
        {
            definition = await contentDefinitionService.AddTypeAsync(name, displayName.Trim());
            name = definition.Name;
        }

        await SaveSettingsAsync(contentDefinitionManager, name, isNew, isNew ? null : displayName, arguments);

        var problems = new List<string>();
        var notes = new List<string>();

        foreach (var part in parts)
        {
            part["contentType"] = name;
            await RunAsync(new SaveContentTypePartTool(), part, GetString(part, "name") ?? GetString(part, "part"));
        }

        foreach (var field in fields)
        {
            field["part"] = name;

            // Only a new field needs a display name; an existing one keeps its own.
            if (GetString(field, "displayName") is null && GetString(field, "fieldType") is not null)
            {
                field["displayName"] = GetString(field, "name");
            }

            await RunAsync(new SaveContentPartFieldTool(), field, GetString(field, "name"));
        }

        definition = await contentDefinitionManager.LoadTypeDefinitionAsync(name);
        await AgentToolSession.CommitAsync(arguments, cancellationToken);

        return AgentToolResults.Json(new
        {
            saved = true,
            created = isNew,
            contentType = definition.Name,
            displayName = definition.DisplayName,
            parts = definition.Parts.Select(part => new
            {
                name = part.Name,
                part = part.PartDefinition.Name == part.Name ? null : part.PartDefinition.Name,
                fields = part.Name == definition.Name
                    ? part.PartDefinition.Fields.Select(field => $"{field.Name} ({field.FieldDefinition.Name})").ToArray()
                    : null,
            }),
            problems = problems.Count == 0 ? null : problems,
            notes = notes.Count == 0 ? null : notes,
            next = problems.Count == 0 ? null : "The rest was saved. Fix these and call again with only the parts and fields that failed.",
        });

        async Task RunAsync(AIFunction tool, JsonObject call, string item)
        {
            var result = (await tool.InvokeAsync(
                new AIFunctionArguments(call.ToDictionary(property => property.Key, property => ToArgument(property.Value), StringComparer.Ordinal))
                {
                    Services = services,
                }.AsStep(),
                cancellationToken))?.ToString();

            // The tools for one part and one field answer with JSON when they save, and with a sentence when they don't.
            if (result?.StartsWith('{') != true)
            {
                // Saying nothing new about a part that is there already is not a mistake here.
                if (result?.Contains("is already attached to the content type", StringComparison.Ordinal) != true)
                {
                    problems.Add($"{item}: {result}");
                }
            }
            else if (GetString(JsonNode.Parse(result).AsObject(), "note") is { } note)
            {
                notes.Add($"{item}: {note}");
            }
        }
    }

    private static async Task SaveSettingsAsync(IContentDefinitionManager contentDefinitionManager, string name, bool isNew, string displayName, AIFunctionArguments arguments)
    {
        var hasDescription = arguments.TryGetFirstString("description", true, out var description);
        var hasStereotype = arguments.TryGetFirstString("stereotype", true, out var stereotype);

        // A widget is added on the page that shows it, never on its own.
        bool? isPage = isNew && hasStereotype && !string.IsNullOrWhiteSpace(stereotype) ? false : null;
        var creatable = Read("creatable") ?? isPage;
        var listable = Read("listable") ?? isPage;
        var draftable = Read("draftable");
        var versionable = Read("versionable");
        var securable = Read("securable");

        if (string.IsNullOrWhiteSpace(displayName) && !hasDescription && !hasStereotype &&
            (creatable ?? listable ?? draftable ?? versionable ?? securable) is null)
        {
            return;
        }

        await contentDefinitionManager.AlterTypeDefinitionAsync(name, type =>
        {
            if (!string.IsNullOrWhiteSpace(displayName))
            {
                type.WithDisplayName(displayName.Trim());
            }

            type.MergeSettings<ContentTypeSettings>(settings =>
            {
                settings.Creatable = creatable ?? settings.Creatable;
                settings.Listable = listable ?? settings.Listable;
                settings.Draftable = draftable ?? settings.Draftable;
                settings.Versionable = versionable ?? settings.Versionable;
                settings.Securable = securable ?? settings.Securable;
                settings.Description = hasDescription ? description : settings.Description;
                settings.Stereotype = hasStereotype ? stereotype?.Trim() : settings.Stereotype;
            });
        });

        bool? Read(string argument)
            => arguments.TryGetFirst<bool>(argument, out var value) ? value : null;
    }

    private static bool TryReadObjects(AIFunctionArguments arguments, string key, string requiredName, out List<JsonObject> items)
    {
        items = [];

        if (!AgentToolArguments.TryReadJsonArray(arguments, key, out var array))
        {
            return false;
        }

        foreach (var node in array ?? [])
        {
            // A name alone is a part or a field without settings.
            var item = node switch
            {
                JsonObject jsonObject => jsonObject.DeepClone().AsObject(),
                JsonValue value when value.TryGetValue<string>(out var text) => new JsonObject { [requiredName] = text },
                _ => null,
            };

            if (item is null || GetString(item, requiredName) is null)
            {
                return false;
            }

            items.Add(item);
        }

        return true;
    }

    private static object ToArgument(JsonNode value)
        => value switch
        {
            JsonValue text when text.TryGetValue<string>(out var content) => (object)content,
            JsonValue answer when answer.TryGetValue<bool>(out var isTrue) => isTrue,
            _ => value,
        };

    private static string GetString(JsonObject item, string name)
        => item[name] is JsonValue value && value.TryGetValue<string>(out var text) && !string.IsNullOrWhiteSpace(text) ? text.Trim() : null;
}
