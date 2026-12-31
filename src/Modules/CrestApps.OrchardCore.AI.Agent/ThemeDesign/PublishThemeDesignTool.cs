using System.Text.Json;
using CrestApps.Core.AI.Extensions;
using CrestApps.OrchardCore.ThemeDesigner.Services;
using Microsoft.Extensions.AI;
using Microsoft.Extensions.DependencyInjection;

namespace CrestApps.OrchardCore.AI.Agent.ThemeDesign;

/// <summary>
/// Publishes an appearance profile as a whole.
/// </summary>
public sealed class PublishThemeDesignTool : ThemeDesignTool
{
    /// <summary>
    /// The tool's name.
    /// </summary>
    public const string TheName = "publishThemeDesign";

    private static readonly JsonElement _jsonSchema = JsonSerializer.Deserialize<JsonElement>(
    """
    {
      "type": "object",
      "properties": {
        "profile": {
          "type": "string",
          "description": "The name of the profile to publish, as getThemeDesignOverview returns it."
        }
      },
      "additionalProperties": false,
      "required": ["profile"]
    }
    """);

    /// <inheritdoc />
    public override string Name => TheName;

    /// <inheritdoc />
    public override string Description => "Publishes an appearance profile as a whole: everyone sees the site with it, in place of the profile that was published. The other profile is kept and can be published again. Nothing is published when anything in the profile would break the site. Only call it when the user asks to publish.";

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

        var publisher = services.GetRequiredService<IThemeProfilePublisher>();
        var plan = await publisher.GetPlanAsync(profile.ProfileId, cancellationToken);
        var result = await publisher.PublishAsync(profile.ProfileId, plan?.Token, cancellationToken);
        var replaced = plan?.PublishedName is { } published && !profile.IsPublished
            ? $" It took the place of '{published}', which is kept."
            : string.Empty;

        return Report(result, $"The profile '{profile.Name}' is published: everyone sees it.{replaced} The user's preview is off, so they see what visitors see. Turn it on with setThemeDesignPreview before you change a profile again.");
    }
}
