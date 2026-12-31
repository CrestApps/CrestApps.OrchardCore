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
          "description": "The name of a profile whose templates, stylesheets, scripts and widgets the new one starts with. Give it only when the user asks for a variation of that profile. Leave it out for a new design, also when the site has other profiles: the profile then starts with the theme as it is, and nothing of another design shows in it."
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
        var copied = string.Empty;
        ThemeDesignResult result;

        if (arguments.TryGetFirstString("copyFrom", out var copyFrom))
        {
            if (await FindProfileAsync(services, copyFrom) is not { } source)
            {
                return NoSuchProfile(copyFrom);
            }

            var items = (await manager.GetAsync(source.ProfileId, cancellationToken))?.Items ?? [];

            copied = items.Count == 0
                ? $" '{source.Name}' has no items, so it starts empty."
                : $" It starts with everything '{source.Name}' has: {string.Join(", ", items.Select(item => $"'{item.Name}'"))}. Change or remove what doesn't belong in this design, such as its texts.";
            result = await manager.DuplicateAsync(source.ProfileId, name, description, cancellationToken);
        }
        else
        {
            result = await manager.CreateAsync(name, description, cancellationToken);
        }

        if (result.Succeeded)
        {
            await manager.SetPreviewAsync(result.Id, cancellationToken);
        }

        return Report(result, $"The profile '{name.Trim()}' is created.{copied} Your changes go into it from now on, and the user sees it while browsing the site. Its review page is {GetReviewUrl(services, result.Id)}: give the user this address, and not the one of the profile before.");
    }
}
