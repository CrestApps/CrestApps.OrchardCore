using System.Text.Json;
using CrestApps.Core.AI.Extensions;
using CrestApps.OrchardCore.ThemeDesigner.Models;
using CrestApps.OrchardCore.ThemeDesigner.Services;
using Microsoft.Extensions.AI;
using Microsoft.Extensions.DependencyInjection;

namespace CrestApps.OrchardCore.AI.Agent.ThemeDesign;

/// <summary>
/// Reads the template the active theme renders a shape with, so a new template can start from its markup.
/// </summary>
public sealed class GetThemeShapeSourceTool : ThemeDesignTool
{
    /// <summary>
    /// The tool's name.
    /// </summary>
    public const string TheName = "getThemeShapeSource";

    // The characters of source one call returns, so a large file can't fill the model's context.
    private const int PartLength = 60_000;

    private static readonly JsonElement _jsonSchema = JsonSerializer.Deserialize<JsonElement>(
    """
    {
      "type": "object",
      "properties": {
        "scope": {
          "type": "string",
          "enum": ["site", "admin"],
          "description": "'site' for the front end (the default), 'admin' for the admin."
        },
        "shapeType": {
          "type": "string",
          "description": "The shape type or alternate, as previewThemePage, findPageTemplates or listThemeShapes returns it, such as Layout or Content__BlogPost."
        },
        "part": {
          "type": "integer",
          "minimum": 1,
          "description": "Which part of a very long template to return. 1 by default; the result says how many there are."
        }
      },
      "additionalProperties": false,
      "required": ["shapeType"]
    }
    """);

    /// <inheritdoc />
    public override string Name => TheName;

    /// <inheritdoc />
    public override string Description => "Returns the source of the template the active theme or a module renders a shape with (Razor or Liquid), so you can write a Liquid template that keeps its structure and data. Razor must be translated to Liquid before it is saved as a template.";

    /// <inheritdoc />
    public override JsonElement JsonSchema => _jsonSchema;

    /// <inheritdoc />
    protected override async ValueTask<object> InvokeAsync(AIFunctionArguments arguments, IServiceProvider services, CancellationToken cancellationToken)
    {
        var scope = GetScope(arguments);

        if (!arguments.TryGetFirstString("shapeType", out var shapeType))
        {
            return "The shapeType argument is required.";
        }

        var source = await services.GetRequiredService<IThemeShapeExplorer>().GetShapeSourceAsync(scope, shapeType, cancellationToken);

        if (source is null)
        {
            return $"The active theme renders no shape named '{shapeType}'. Preview the page it is on with previewThemePage to see its name, or search with listThemeShapes.";
        }

        if (!arguments.TryGetFirst<int>("part", out var part) || part < 1)
        {
            part = 1;
        }

        var parts = ThemePageMarkup.Split(source.Content, PartLength, '\n');

        if (part > parts.Count)
        {
            return $"The template has {parts.Count} part(s), so there is no part {part}.";
        }

        var note = string.Equals(source.ShapeType, shapeType.Trim(), StringComparison.OrdinalIgnoreCase)
            ? null
            : $"The theme has no template named '{shapeType}'. This is the one for the shorter name '{source.ShapeType}'. Start from it, or from the one previewThemePage names for that part of the page, and save yours as '{shapeType}'.";

        if (source.Language == "code")
        {
            note = $"{note} Code draws this shape, so there is no source to read. A template with its name replaces it: start from the markup previewThemePage shows for it, and from the modelProperties it lists.".Trim();
        }

        return Serialize(new
        {
            source.ShapeType,
            source.BindingSource,
            source.Language,
            note,
            part,
            parts = parts.Count,
            next = part < parts.Count ? $"This is part {part} of {parts.Count}. Call again with part {part + 1} for the rest." : null,
            Content = source.Content is null ? null : parts[part - 1],
        });
    }
}
