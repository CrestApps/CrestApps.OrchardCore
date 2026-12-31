using System.Text.Json;
using CrestApps.Core.AI.Extensions;
using Microsoft.Extensions.AI;

namespace CrestApps.OrchardCore.AI.Agent.ThemeDesign;

/// <summary>
/// Discards the unpublished changes of an appearance profile.
/// </summary>
public sealed class DiscardThemeDesignTool : ThemeDesignTool
{
    /// <summary>
    /// The tool's name.
    /// </summary>
    public const string TheName = "discardThemeDesign";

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
    public override string Description => "Takes an appearance profile back to how it was last published, or deletes it when it was never published. Only call it when the user asks to discard the changes or start over.";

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

        return profile.LastPublishedUtc is null
            ? Report(await GetProfileManager(services).DeleteAsync(profile.ProfileId, cancellationToken), $"The profile '{profile.Name}' was never published, so it is deleted.")
            : Report(await GetItemManager(services).RevertAllAsync(profile.ProfileId, cancellationToken), $"The profile '{profile.Name}' is back to how it was last published.");
    }
}
