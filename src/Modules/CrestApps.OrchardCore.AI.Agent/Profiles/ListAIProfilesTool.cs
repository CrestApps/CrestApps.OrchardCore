using System.Text.Json;
using System.Text.Json.Nodes;
using CrestApps.Core;
using CrestApps.Core.AI.Extensions;
using CrestApps.Core.AI.Models;
using CrestApps.Core.AI.Profiles;
using CrestApps.OrchardCore.AI.Core;
using Microsoft.Extensions.AI;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.Logging;

namespace CrestApps.OrchardCore.AI.Agent.Profiles;

/// <summary>
/// Represents the list AI profiles tool.
/// </summary>
public sealed class ListAIProfilesTool : AIFunction
{
    public const string TheName = "listAIProfiles";

    private static readonly JsonElement _jsonSchema = JsonSerializer.Deserialize<JsonElement>(
    """
    {
      "type": "object",
      "properties": {
        "type": {
          "type": "string",
          "description": "Optional. Filter profiles by type: 'Chat', 'Utility', 'TemplatePrompt' or 'Agent'.",
          "enum": [
            "Chat",
            "Utility",
            "TemplatePrompt",
            "Agent"
          ]
        },
        "onlyWithMetricsEnabled": {
          "type": "boolean",
          "description": "Optional. When true, only return profiles that have session analytics metrics enabled."
        },
        "onlyWithDataExtraction": {
          "type": "boolean",
          "description": "Optional. When true, only return profiles that have data extraction enabled."
        },
        "onlyWithPostSessionProcessing": {
          "type": "boolean",
          "description": "Optional. When true, only return profiles that have post-session processing enabled."
        }
      },
      "additionalProperties": false
    }
    """);

    public override string Name => TheName;

    public override string Description =>
        "Lists AI profiles with optional filters. " +
        "Can filter by profile type and by enabled features such as session analytics, data extraction, or post-session processing.";

    public override JsonElement JsonSchema => _jsonSchema;

    public override IReadOnlyDictionary<string, object> AdditionalProperties { get; } = new Dictionary<string, object>()
    {
        ["Strict"] = false,
    };

    protected override async ValueTask<object> InvokeCoreAsync(AIFunctionArguments arguments, CancellationToken cancellationToken)
    {
        ArgumentNullException.ThrowIfNull(arguments);
        ArgumentNullException.ThrowIfNull(arguments.Services);

        if (!await AgentToolAuthorization.IsAuthorizedAsync(arguments.Services, AIPermissions.ManageAIProfiles))
        {
            return AIToolCallerAuthorization.NotAllowedMessage;
        }

        var logger = arguments.Services.GetRequiredService<ILogger<ListAIProfilesTool>>();

        if (logger.IsEnabled(LogLevel.Debug))
        {
            logger.LogDebug("AI tool '{ToolName}' invoked.", Name);
        }

        var profileManager = arguments.Services.GetRequiredService<IAIProfileManager>();

        var profiles = (await profileManager.GetAllAsync(cancellationToken)).ToList();

        // The agents that enabled features add in code are not stored, so only the list of agents has them. They are
        // listed as built in: they can be ticked on a profile but not changed.
        var storedIds = profiles.Select(profile => profile.ItemId).ToHashSet(StringComparer.Ordinal);
        var storedNames = profiles.Select(profile => profile.Name).ToHashSet(StringComparer.OrdinalIgnoreCase);
        profiles.AddRange((await profileManager.GetAsync(AIProfileType.Agent, cancellationToken) ?? [])
            .Where(agent => !storedIds.Contains(agent.ItemId) && !storedNames.Contains(agent.Name)));

        if (arguments.TryGetFirstString("type", out var typeStr)

            && Enum.TryParse<AIProfileType>(typeStr, ignoreCase: true, out var profileType))
        {
            profiles = profiles.Where(p => p.Type == profileType).ToList();
        }

        if (arguments.TryGetFirst<bool>("onlyWithMetricsEnabled", out var metricsEnabled) && metricsEnabled)
        {
            profiles = profiles.Where(p => p.GetOrCreate<AnalyticsMetadata>().EnableSessionMetrics).ToList();
        }

        if (arguments.TryGetFirst<bool>("onlyWithDataExtraction", out var dataExtraction) && dataExtraction)
        {
            profiles = profiles.Where(p => p.GetSettings<AIProfileDataExtractionSettings>().EnableDataExtraction).ToList();
        }

        if (arguments.TryGetFirst<bool>("onlyWithPostSessionProcessing", out var postSession) && postSession)
        {
            profiles = profiles.Where(p => p.GetSettings<AIProfilePostSessionSettings>().EnablePostSessionProcessing).ToList();
        }

        var result = profiles.Select(p => new JsonObject
        {
            ["id"] = p.ItemId,
            ["name"] = p.Name,
            ["displayText"] = p.DisplayText,
            ["type"] = p.Type.ToString(),
            ["builtIn"] = !storedIds.Contains(p.ItemId),
            ["metricsEnabled"] = p.GetOrCreate<AnalyticsMetadata>().EnableSessionMetrics,
            ["dataExtractionEnabled"] = p.GetSettings<AIProfileDataExtractionSettings>().EnableDataExtraction,
            ["postSessionProcessingEnabled"] = p.GetSettings<AIProfilePostSessionSettings>().EnablePostSessionProcessing,
        }).ToList();

        if (logger.IsEnabled(LogLevel.Debug))
        {
            logger.LogDebug("AI tool '{ToolName}' completed.", Name);
        }

        return JsonSerializer.Serialize(new { profiles = result, count = result.Count });
    }
}
