using System.Text.Json;
using CrestApps.Core.AI.Extensions;
using CrestApps.OrchardCore.ThemeDesigner.Models;
using Microsoft.Extensions.AI;

namespace CrestApps.OrchardCore.AI.Agent.ThemeDesign;

/// <summary>
/// Lists the stylesheets and scripts of the profile and the site.
/// </summary>
public sealed class ListSiteResourcesTool : ThemeDesignTool
{
    /// <summary>
    /// The tool's name.
    /// </summary>
    public const string TheName = "listSiteResources";

    private static readonly JsonElement _jsonSchema = JsonSerializer.Deserialize<JsonElement>(
    """
    {
      "type": "object",
      "properties": {

      },
      "additionalProperties": false
    }
    """);

    /// <inheritdoc />
    public override string Name => TheName;

    /// <inheritdoc />
    public override string Description => "Lists the stylesheets and scripts: those of the current profile, with how each changed since the profile was last published, and those the site has of its own underneath.";

    /// <inheritdoc />
    public override JsonElement JsonSchema => _jsonSchema;

    /// <inheritdoc />
    protected override async ValueTask<object> InvokeAsync(AIFunctionArguments arguments, IServiceProvider services, CancellationToken cancellationToken)
    {
        return Serialize(new
        {
            resources = await ListItemsAsync(services, row => ThemeProfileItemKinds.IsResource(row.Item.Kind)),
        });
    }
}
