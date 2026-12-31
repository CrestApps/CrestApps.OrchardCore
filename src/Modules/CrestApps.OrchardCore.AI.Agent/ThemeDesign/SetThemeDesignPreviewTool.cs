using System.Text.Json;
using CrestApps.Core.AI.Extensions;
using Microsoft.Extensions.AI;

namespace CrestApps.OrchardCore.AI.Agent.ThemeDesign;

/// <summary>
/// Turns the preview of the profile the user works on on or off.
/// </summary>
public sealed class SetThemeDesignPreviewTool : ThemeDesignTool
{
    /// <summary>
    /// The tool's name.
    /// </summary>
    public const string TheName = "setThemeDesignPreview";

    private static readonly JsonElement _jsonSchema = JsonSerializer.Deserialize<JsonElement>(
    """
    {
      "type": "object",
      "properties": {
        "enabled": {
          "type": "boolean",
          "description": "True to show the profile, false to show the site as visitors see it."
        }
      },
      "additionalProperties": false,
      "required": ["enabled"]
    }
    """);

    /// <inheritdoc />
    public override string Name => TheName;

    /// <inheritdoc />
    public override string Description => "Turns on or off whether the user sees the profile they work on while browsing the site. The profile is kept either way.";

    /// <inheritdoc />
    public override JsonElement JsonSchema => _jsonSchema;

    /// <inheritdoc />
    protected override async ValueTask<object> InvokeAsync(AIFunctionArguments arguments, IServiceProvider services, CancellationToken cancellationToken)
    {
        if (!arguments.TryGetFirst<bool>("enabled", out var enabled))
        {
            return "The enabled argument is required.";
        }

        var manager = GetProfileManager(services);

        if (!enabled)
        {
            return Report(await manager.SetPreviewAsync(null, cancellationToken), "The user sees the site as visitors do while browsing. The profile is kept.");
        }

        return await manager.GetCurrentAsync(cancellationToken) is { } profile
            ? Report(await manager.SetPreviewAsync(profile.ProfileId, cancellationToken), $"The user sees the profile '{profile.Name}' while browsing the site.")
            : NoProfile;
    }
}
