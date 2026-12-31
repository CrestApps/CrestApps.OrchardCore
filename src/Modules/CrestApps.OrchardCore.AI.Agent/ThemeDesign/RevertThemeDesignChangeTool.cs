using System.Text.Json;
using CrestApps.Core.AI.Extensions;
using CrestApps.OrchardCore.ThemeDesigner.Models;
using CrestApps.OrchardCore.ThemeDesigner.Services;
using Microsoft.Extensions.AI;

namespace CrestApps.OrchardCore.AI.Agent.ThemeDesign;

/// <summary>
/// Takes one item of the profile back to how it was last published.
/// </summary>
public sealed class RevertThemeDesignChangeTool : ThemeDesignTool
{
    /// <summary>
    /// The tool's name.
    /// </summary>
    public const string TheName = "revertThemeDesignChange";

    private static readonly JsonElement _jsonSchema = JsonSerializer.Deserialize<JsonElement>(
    """
    {
      "type": "object",
      "properties": {
        "kind": {
          "type": "string",
          "enum": ["SiteTemplate", "AdminTemplate", "Stylesheet", "Script"],
          "description": "What the item is."
        },
        "name": {
          "type": "string",
          "description": "The template, stylesheet or script name."
        }
      },
      "additionalProperties": false,
      "required": ["kind", "name"]
    }
    """);

    /// <inheritdoc />
    public override string Name => TheName;

    /// <inheritdoc />
    public override string Description => "Takes one item of the current profile back to how it was when the profile was last published, or out of the profile when it was added since.";

    /// <inheritdoc />
    public override JsonElement JsonSchema => _jsonSchema;

    /// <inheritdoc />
    protected override async ValueTask<object> InvokeAsync(AIFunctionArguments arguments, IServiceProvider services, CancellationToken cancellationToken)
    {
        if (!arguments.TryGetFirstString("kind", out var kind) || !arguments.TryGetFirstString("name", out var name))
        {
            return "The kind and name arguments are required.";
        }

        if (await GetProfileManager(services).GetCurrentAsync(cancellationToken) is not { } profile)
        {
            return NoProfile;
        }

        if (new ThemeProfileContent(profile.Items).Find(kind, name) is { } item)
        {
            // What a design added since then would be gone, and the pages with it.
            if (StarterDesignReview.IsOfDesign(profile, item.Kind, item.Name) &&
                (await GetItemManager(services).ListAsync(profile.ProfileId, cancellationToken: cancellationToken)).Any(row => row.Item.ItemId == item.ItemId && row.Status == ThemeDesignChangeStatus.Added))
            {
                return $"Nothing was changed: the profile had no '{item.Name}' when it was last published, so it would be gone, and it is a part of the starter design. To put it back as the design makes it, call applyStarterDesign with existingItems replace.";
            }

            return Report(await GetItemManager(services).RevertAsync(profile.ProfileId, item.ItemId, cancellationToken), $"'{item.Name}' is back to how it was last published in the profile '{profile.Name}'.");
        }

        return $"The profile '{profile.Name}' has no such item. If it was taken out of the profile, the user can take it back from a published version of the profile.";
    }
}
