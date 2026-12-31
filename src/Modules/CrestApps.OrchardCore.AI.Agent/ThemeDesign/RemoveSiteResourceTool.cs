using System.Text.Json;
using CrestApps.Core.AI.Extensions;
using CrestApps.OrchardCore.ThemeDesigner.Models;
using Microsoft.Extensions.AI;

namespace CrestApps.OrchardCore.AI.Agent.ThemeDesign;

/// <summary>
/// Takes a stylesheet or script out of the profile.
/// </summary>
public sealed class RemoveSiteResourceTool : ThemeDesignTool
{
    /// <summary>
    /// The tool's name.
    /// </summary>
    public const string TheName = "removeSiteResource";

    private static readonly JsonElement _jsonSchema = JsonSerializer.Deserialize<JsonElement>(
    """
    {
      "type": "object",
      "properties": {
        "name": {
          "type": "string",
          "description": "The resource name."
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
    public override string Description => "Takes a stylesheet or script out of the current profile. When only the site has it of its own, the profile leaves it out instead. Visitors see nothing until the profile is published.";

    /// <inheritdoc />
    public override JsonElement JsonSchema => _jsonSchema;

    /// <inheritdoc />
    protected override async ValueTask<object> InvokeAsync(AIFunctionArguments arguments, IServiceProvider services, CancellationToken cancellationToken)
    {
        if (!arguments.TryGetFirstString("name", out var name))
        {
            return "The name argument is required.";
        }

        var kind = ThemeProfileItemKinds.Stylesheet;

        return StarterDesignReview.FindRemovalProblem(arguments, await GetProfileManager(services).GetCurrentAsync(cancellationToken), kind, name)
            ?? await RemoveItemAsync(services, kind, name);
    }
}
