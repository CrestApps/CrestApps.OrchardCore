using System.Text.Json;
using CrestApps.Core.AI.Extensions;
using CrestApps.OrchardCore.AI.Core;
using Microsoft.Extensions.AI;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.Logging;
using OrchardCore.DisplayManagement.Extensions;
using OrchardCore.Environment.Shell;

namespace CrestApps.OrchardCore.AI.Agent.Features;

/// <summary>
/// Represents the enable feature tool.
/// </summary>
public sealed class EnableFeatureTool : AIFunction
{
    public const string TheName = "enableSiteFeature";

    private static readonly JsonElement _jsonSchema = JsonSerializer.Deserialize<JsonElement>(
    $$"""
    {
      "type": "object",
      "properties": {
        {{TenantFeatureScope.TenantProperty}},
        "featureIds": {
          "type": "array",
          "items": {
            "type": "string"
          },
          "minItems": 1,
          "description": "A list of unique feature IDs to enable."
        }
      },
      "additionalProperties": false,
      "required": [
        "featureIds"
      ]
    }
    """);

    public override string Name => TheName;

    public override string Description => "Enables feature site features";

    public override JsonElement JsonSchema => _jsonSchema;

    public override IReadOnlyDictionary<string, object> AdditionalProperties { get; } = new Dictionary<string, object>()
    {
        ["Strict"] = false,
    };

    protected override async ValueTask<object> InvokeCoreAsync(AIFunctionArguments arguments, CancellationToken cancellationToken)
    {
        ArgumentNullException.ThrowIfNull(arguments);

        ArgumentNullException.ThrowIfNull(arguments.Services);

        // The permission the Features page checks before a feature is turned on or off.
        if (!await AgentToolAuthorization.IsAuthorizedAsync(arguments.Services, OrchardCorePermissions.ManageFeatures))
        {
            return AIToolCallerAuthorization.NotAllowedMessage;
        }

        return await TenantFeatureScope.RunAsync(arguments.Services, TenantFeatureScope.ReadTenant(arguments), async services =>
        {
            var logger = services.GetRequiredService<ILogger<EnableFeatureTool>>();

            if (logger.IsEnabled(LogLevel.Debug))
            {
                logger.LogDebug("AI tool '{ToolName}' invoked.", Name);
            }

            var shellFeaturesManager = services.GetRequiredService<IShellFeaturesManager>();

            if (!arguments.TryGetFirst<HashSet<string>>("featureIds", out var featureIds))
            {
                logger.LogWarning("AI tool '{ToolName}' failed: missing 'featureIds' argument.", Name);

                return "Unable to find a featureIds argument in the function arguments.";
            }

            if (featureIds.Count == 0)
            {
                logger.LogWarning("AI tool '{ToolName}' failed: 'featureIds' argument is empty.", Name);

                return "The featureIds argument is required.";
            }

            var features = (await shellFeaturesManager.GetAvailableFeaturesAsync())
                .Where(feature => featureIds.Contains(feature.Id) && !feature.EnabledByDependencyOnly && !feature.IsTheme());

            if (!features.Any())
            {
                logger.LogWarning("AI tool '{ToolName}' failed: no valid features found for the provided IDs.", Name);

                return "Invalid feature ids provided";
            }

            await shellFeaturesManager.EnableFeaturesAsync(features, true);

            if (logger.IsEnabled(LogLevel.Debug))
            {
                logger.LogDebug("AI tool '{ToolName}' completed.", Name);
            }

            return $"The feature(s) were enabled successfully. {JsonSerializer.Serialize(features.Select(feature => feature.AsAIObject(true)))}";
        });
    }
}
