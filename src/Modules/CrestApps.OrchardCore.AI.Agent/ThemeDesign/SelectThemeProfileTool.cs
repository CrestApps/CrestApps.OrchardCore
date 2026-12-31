using System.Text.Json;
using CrestApps.Core.AI.Extensions;
using Microsoft.Extensions.AI;

namespace CrestApps.OrchardCore.AI.Agent.ThemeDesign;

/// <summary>
/// Makes a profile the one the user works on.
/// </summary>
public sealed class SelectThemeProfileTool : ThemeDesignTool
{
    /// <summary>
    /// The tool's name.
    /// </summary>
    public const string TheName = "selectThemeProfile";

    private static readonly JsonElement _jsonSchema = JsonSerializer.Deserialize<JsonElement>(
    """
    {
      "type": "object",
      "properties": {
        "profile": {
          "type": "string",
          "description": "The name of the profile, as getThemeDesignOverview returns it."
        }
      },
      "additionalProperties": false,
      "required": ["profile"]
    }
    """);

    /// <inheritdoc />
    public override string Name => TheName;

    /// <inheritdoc />
    public override string Description => "Makes an appearance profile the one the other tools read and change, and shows it to the user while they browse. It changes nothing for visitors.";

    /// <inheritdoc />
    public override JsonElement JsonSchema => _jsonSchema;

    /// <inheritdoc />
    protected override async ValueTask<object> InvokeAsync(AIFunctionArguments arguments, IServiceProvider services, CancellationToken cancellationToken)
    {
        if (!arguments.TryGetFirstString("profile", out var name))
        {
            return "The profile argument is required.";
        }

        if (await FindProfileAsync(services, name) is not { } profile)
        {
            return NoSuchProfile(name);
        }

        var manager = GetProfileManager(services);
        var result = await manager.SelectAsync(profile.ProfileId, cancellationToken);

        if (result.Succeeded)
        {
            result = await manager.SetPreviewAsync(profile.ProfileId, cancellationToken);
        }

        return Report(result, $"You work on the profile '{profile.Name}' now, and the user sees it while browsing the site. Its review page is {GetReviewUrl(services, profile.ProfileId)}: give the user this address, and not the one of the profile before.");
    }
}
