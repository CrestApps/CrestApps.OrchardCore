using System.Text.Json;
using CrestApps.Core.AI.Extensions;
using CrestApps.OrchardCore.ThemeDesigner.Models;
using Microsoft.Extensions.AI;

namespace CrestApps.OrchardCore.AI.Agent.ThemeDesign;

/// <summary>
/// Reads a shape template as the profile and the site have it.
/// </summary>
public sealed class GetShapeTemplateTool : ThemeDesignTool
{
    /// <summary>
    /// The tool's name.
    /// </summary>
    public const string TheName = "getShapeTemplate";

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
        "name": {
          "type": "string",
          "description": "The template name: the shape it renders, such as Layout."
        }
      },
      "additionalProperties": false,
      "required": ["name"]
    }
    """);

    /// <inheritdoc />
    public override string Name => TheName;

    /// <inheritdoc />
    public override string Description => "Returns a front-end or admin shape template's Liquid as the current profile has it, as it was when the profile was last published, and as the site has it of its own. Pass its revision to saveShapeTemplate when someone else changed it last.";

    /// <inheritdoc />
    public override JsonElement JsonSchema => _jsonSchema;

    /// <inheritdoc />
    protected override async ValueTask<object> InvokeAsync(AIFunctionArguments arguments, IServiceProvider services, CancellationToken cancellationToken)
    {
        if (!arguments.TryGetFirstString("name", out var name))
        {
            return "The name argument is required.";
        }

        return await DescribeItemAsync(services, ThemeProfileItemKinds.GetTemplateKind(GetScope(arguments)), name)
            ?? $"Neither the profile nor the site has a template named '{name}'. Use getThemeShapeSource to read the theme's own template.";
    }
}
