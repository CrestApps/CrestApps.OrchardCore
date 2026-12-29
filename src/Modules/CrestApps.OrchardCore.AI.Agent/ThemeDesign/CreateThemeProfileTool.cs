using System.Text.Json;
using CrestApps.Core.AI.Extensions;
using CrestApps.OrchardCore.ThemeDesigner.Services;
using Microsoft.Extensions.AI;

namespace CrestApps.OrchardCore.AI.Agent.ThemeDesign;

/// <summary>
/// Creates an appearance profile and makes it the one the user works on.
/// </summary>
public sealed class CreateThemeProfileTool : ThemeDesignTool
{
    /// <summary>
    /// The tool's name.
    /// </summary>
    public const string TheName = "createThemeProfile";

    private static readonly JsonElement _jsonSchema = JsonSerializer.Deserialize<JsonElement>(
    """
    {
      "type": "object",
      "properties": {
        "name": {
          "type": "string",
          "description": "What to call the profile, such as Holiday."
        },
        "description": {
          "type": "string",
          "description": "What the profile is for, or when to publish it."
        },
        "copyFrom": {
          "type": "string",
          "description": "The name of a profile whose items the new one starts with. Without it the profile starts empty: the theme as it is."
        }
      },
      "additionalProperties": false,
      "required": ["name"]
    }
    """);

    /// <inheritdoc />
    public override string Name => TheName;

    /// <inheritdoc />
    public override string Description => "Creates an appearance profile, a named set of templates, stylesheets and scripts that is published as a whole, and makes it the one the other tools change. The user previews it at once; visitors see nothing until it is published. Create one when the user wants another look next to the ones the site has, such as a holiday design. Not needed for changes to the current profile.";

    /// <inheritdoc />
    public override JsonElement JsonSchema => _jsonSchema;

    /// <inheritdoc />
    protected override async ValueTask<object> InvokeAsync(AIFunctionArguments arguments, IServiceProvider services, CancellationToken cancellationToken)
    {
        if (!arguments.TryGetFirstString("name", out var name))
        {
            return "The name argument is required.";
        }

        arguments.TryGetFirstString("description", out var description);

        var manager = GetProfileManager(services);
        ThemeDesignResult result;

        if (arguments.TryGetFirstString("copyFrom", out var copyFrom))
        {
            if (await FindProfileAsync(services, copyFrom) is not { } source)
            {
                return NoSuchProfile(copyFrom);
            }

            result = await manager.DuplicateAsync(source.ProfileId, name, description);
        }
        else
        {
            result = await manager.CreateAsync(name, description);
        }

        if (result.Succeeded)
        {
            await manager.SetPreviewAsync(result.Id);
        }

        return Report(result, $"The profile '{name.Trim()}' is created. Your changes go into it from now on, and the user sees it while browsing the site.");
    }
}
