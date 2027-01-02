using System.Text.Json;
using CrestApps.Core.AI.Extensions;
using CrestApps.OrchardCore.ThemeDesigner.Models;
using Microsoft.Extensions.AI;

namespace CrestApps.OrchardCore.AI.Agent.ThemeDesign;

/// <summary>
/// Takes a shape template out of the profile.
/// </summary>
public sealed class RemoveShapeTemplateTool : ThemeDesignTool
{
    /// <summary>
    /// The tool's name.
    /// </summary>
    public const string TheName = "removeShapeTemplate";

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
          "description": "The template name."
        },
        "changesDesign": {
          "type": "boolean",
          "description": "Only for a part of a starter design: true when the user asked for exactly this to go."
        }
      },
      "additionalProperties": false,
      "required": ["name"]
    }
    """);

    /// <inheritdoc />
    public override string Name => TheName;

    /// <inheritdoc />
    public override string Description => "Takes a front-end or admin template out of the current profile. When only the site has it of its own, the profile leaves it out instead, so the theme's own template is used with this profile. Visitors see nothing until the profile is published.";

    /// <inheritdoc />
    public override JsonElement JsonSchema => _jsonSchema;

    /// <inheritdoc />
    protected override async ValueTask<object> InvokeAsync(AIFunctionArguments arguments, IServiceProvider services, CancellationToken cancellationToken)
    {
        if (!arguments.TryGetFirstString("name", out var name))
        {
            return "The name argument is required.";
        }

        var kind = ThemeProfileItemKinds.GetTemplateKind(GetScope(arguments));

        return StarterDesignReview.FindRemovalProblem(arguments, await GetProfileManager(services).GetCurrentAsync(cancellationToken), kind, name)
            ?? await RemoveItemAsync(services, kind, name);
    }
}
