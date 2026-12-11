using System.Text.Json;
using System.Text.Json.Nodes;
using CrestApps.Core.AI.Extensions;
using CrestApps.OrchardCore.AI.Core;
using Microsoft.Extensions.AI;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.Options;
using OrchardCore;
using OrchardCore.DataPipelines.Models;
using OrchardCore.DataPipelines.Steps;

namespace CrestApps.OrchardCore.AI.Agent.DataPipelines;

/// <summary>
/// Reads and creates data pipelines through Orchard Core's own <c>DataPipelines</c> deployment and recipe steps, the
/// way <c>saveAdminMenu</c> works: the pipeline manager lives in the Data Pipelines module, which this module doesn't
/// reference (issue 1412, O13). The export holds each pipeline's published definition, or its draft when it was never
/// published, with protected values (passwords) removed. A pipeline's draft, publishing, runs and versions are not
/// reachable this way; they wait for Orchard Core (D5).
/// </summary>
internal static class DataPipelineStepRoute
{
    public const string StepName = "DataPipelines";

    public static async Task<List<JsonObject>> ReadAsync(IServiceProvider services)
    {
        var steps = await DeploymentPlanRunner.RunStepAsync(services, StepName);

        if (steps is null)
        {
            return null;
        }

        return steps
            .Where(step => string.Equals(step["name"]?.GetValue<string>(), StepName, StringComparison.OrdinalIgnoreCase))
            .SelectMany(step => step["Pipelines"] as JsonArray ?? [])
            .OfType<JsonObject>()
            .ToList();
    }

    public static string Text(JsonObject node, string name)
        => node[name] is JsonValue value && value.TryGetValue<string>(out var text) ? text : null;

    public static JsonArray Steps(JsonObject pipeline)
        => pipeline["Definition"]?["Steps"] as JsonArray ?? [];

    public static JsonArray Connections(JsonObject pipeline)
        => pipeline["Definition"]?["Connections"] as JsonArray ?? [];
}

/// <summary>
/// Lists the data pipelines with their name, description, whether they are enabled and their steps' types.
/// </summary>
public sealed class ListDataPipelinesTool : AIFunction
{
    /// <summary>
    /// The name of the tool.
    /// </summary>
    public const string TheName = "listDataPipelines";

    private static readonly JsonElement _jsonSchema = JsonSerializer.Deserialize<JsonElement>(
    """
    {
      "type": "object",
      "properties": {
        "query": { "type": "string", "description": "Only the pipelines whose name or description contains this text." }
      },
      "additionalProperties": false
    }
    """);

    /// <inheritdoc/>
    public override string Name => TheName;

    /// <inheritdoc/>
    public override string Description => "Lists the data pipelines with their id, name, description, whether they are enabled and the types of their steps.";

    /// <inheritdoc/>
    public override JsonElement JsonSchema => _jsonSchema;

    /// <inheritdoc/>
    public override IReadOnlyDictionary<string, object> AdditionalProperties { get; } = new Dictionary<string, object> { ["Strict"] = false };

    /// <inheritdoc/>
    protected override async ValueTask<object> InvokeCoreAsync(AIFunctionArguments arguments, CancellationToken cancellationToken)
    {
        ArgumentNullException.ThrowIfNull(arguments);
        ArgumentNullException.ThrowIfNull(arguments.Services);

        var services = arguments.Services;

        if (!await AgentToolAuthorization.IsAuthorizedAsync(services, OrchardCorePermissions.ViewDataPipelines))
        {
            return AIToolCallerAuthorization.NotAllowedMessage;
        }

        var pipelines = await DataPipelineStepRoute.ReadAsync(services);

        if (pipelines is null)
        {
            return "Nothing was listed: the Data Pipelines feature, or Deployment, is off on this site.";
        }

        arguments.TryGetFirstString("query", out var query);
        query = query?.Trim();

        var matches = pipelines
            .Where(pipeline => string.IsNullOrEmpty(query) ||
                DataPipelineStepRoute.Text(pipeline, "Name")?.Contains(query, StringComparison.OrdinalIgnoreCase) == true ||
                DataPipelineStepRoute.Text(pipeline, "Description")?.Contains(query, StringComparison.OrdinalIgnoreCase) == true)
            .OrderBy(pipeline => DataPipelineStepRoute.Text(pipeline, "Name"), StringComparer.CurrentCultureIgnoreCase)
            .ToList();

        return AgentToolResults.Json(new
        {
            total = matches.Count,
            pipelines = matches.Select(pipeline => new
            {
                id = DataPipelineStepRoute.Text(pipeline, "PipelineId"),
                name = DataPipelineStepRoute.Text(pipeline, "Name"),
                description = DataPipelineStepRoute.Text(pipeline, "Description"),
                enabled = pipeline["IsEnabled"] is JsonValue enabled && enabled.TryGetValue<bool>(out var isEnabled) && isEnabled,
                stepTypes = DataPipelineStepRoute.Steps(pipeline).OfType<JsonObject>().Select(step => DataPipelineStepRoute.Text(step, "Type")).Distinct().ToArray(),
            }).ToList(),
            note = "Runs, schedules and versions are on the Data Pipelines page.",
        });
    }
}

/// <summary>
/// Reads one data pipeline's steps, their settings and the connections between them.
/// </summary>
public sealed class GetDataPipelineTool : AIFunction
{
    /// <summary>
    /// The name of the tool.
    /// </summary>
    public const string TheName = "getDataPipeline";

    private static readonly JsonElement _jsonSchema = JsonSerializer.Deserialize<JsonElement>(
    """
    {
      "type": "object",
      "properties": {
        "pipelineId": { "type": "string", "description": "The pipeline's id, from listDataPipelines." }
      },
      "required": ["pipelineId"],
      "additionalProperties": false
    }
    """);

    /// <inheritdoc/>
    public override string Name => TheName;

    /// <inheritdoc/>
    public override string Description => "Reads a data pipeline's steps (type, title and settings) and the connections between them: its published version, or its draft when it was never published. Passwords are never shown.";

    /// <inheritdoc/>
    public override JsonElement JsonSchema => _jsonSchema;

    /// <inheritdoc/>
    public override IReadOnlyDictionary<string, object> AdditionalProperties { get; } = new Dictionary<string, object> { ["Strict"] = false };

    /// <inheritdoc/>
    protected override async ValueTask<object> InvokeCoreAsync(AIFunctionArguments arguments, CancellationToken cancellationToken)
    {
        ArgumentNullException.ThrowIfNull(arguments);
        ArgumentNullException.ThrowIfNull(arguments.Services);

        var services = arguments.Services;

        if (!await AgentToolAuthorization.IsAuthorizedAsync(services, OrchardCorePermissions.ViewDataPipelines))
        {
            return AIToolCallerAuthorization.NotAllowedMessage;
        }

        if (!arguments.TryGetFirstString("pipelineId", out var pipelineId) || string.IsNullOrWhiteSpace(pipelineId))
        {
            return "Nothing was read: give the pipelineId. Use listDataPipelines to find it.";
        }

        var pipelines = await DataPipelineStepRoute.ReadAsync(services);

        if (pipelines is null)
        {
            return "Nothing was read: the Data Pipelines feature, or Deployment, is off on this site.";
        }

        var pipeline = pipelines.FirstOrDefault(candidate => string.Equals(DataPipelineStepRoute.Text(candidate, "PipelineId"), pipelineId.Trim(), StringComparison.Ordinal));

        if (pipeline is null)
        {
            return $"Nothing was read: there is no data pipeline with the id '{pipelineId.Trim()}'. Use listDataPipelines to find it.";
        }

        return AgentToolResults.Json(new
        {
            id = DataPipelineStepRoute.Text(pipeline, "PipelineId"),
            name = DataPipelineStepRoute.Text(pipeline, "Name"),
            description = DataPipelineStepRoute.Text(pipeline, "Description"),
            enabled = pipeline["IsEnabled"]?.DeepClone(),
            steps = DataPipelineStepRoute.Steps(pipeline).DeepClone(),
            connections = DataPipelineStepRoute.Connections(pipeline).DeepClone(),
            note = "This is the published version, or the draft of a pipeline never published. Unpublished changes, runs and versions are on the pipeline's designer page.",
        });
    }
}

/// <summary>
/// Creates a data pipeline with its steps and connections as a draft, through Orchard Core's <c>DataPipelines</c>
/// recipe step, which never publishes: runs use a pipeline only once a person publishes it on its designer page, with
/// their own access. An existing pipeline is not changed here: its unpublished draft and passwords are not readable
/// from the chat, so replacing its draft would lose them.
/// </summary>
public sealed class SaveDataPipelineDraftTool : AIFunction
{
    /// <summary>
    /// The name of the tool.
    /// </summary>
    public const string TheName = "saveDataPipelineDraft";

    private static readonly JsonElement _jsonSchema = JsonSerializer.Deserialize<JsonElement>(
    """
    {
      "type": "object",
      "properties": {
        "name": { "type": "string", "description": "The new pipeline's name." },
        "description": { "type": "string" },
        "enabled": { "type": "boolean", "description": "Whether the pipeline may run once published. Defaults to true." },
        "steps": { "type": "array", "items": { "type": "object" }, "description": "The steps, in the shape getDataPipeline returns: StepId, Type (from listDataPipelineStepTypes), Title, X, Y and the step's settings." },
        "connections": { "type": "array", "items": { "type": "object" }, "description": "The connections: SourceStepId, SourcePort, TargetStepId and TargetPort, with the ports listDataPipelineStepTypes names." }
      },
      "required": ["name", "steps"],
      "additionalProperties": false
    }
    """);

    /// <inheritdoc/>
    public override string Name => TheName;

    /// <inheritdoc/>
    public override string Description => "Creates a data pipeline as a draft, with its steps and connections. It is not published: a person reviews and publishes it on the pipeline's designer page. Existing pipelines are changed on that page.";

    /// <inheritdoc/>
    public override JsonElement JsonSchema => _jsonSchema;

    /// <inheritdoc/>
    public override IReadOnlyDictionary<string, object> AdditionalProperties { get; } = new Dictionary<string, object> { ["Strict"] = false };

    /// <inheritdoc/>
    protected override async ValueTask<object> InvokeCoreAsync(AIFunctionArguments arguments, CancellationToken cancellationToken)
    {
        ArgumentNullException.ThrowIfNull(arguments);
        ArgumentNullException.ThrowIfNull(arguments.Services);

        var services = arguments.Services;

        if (!await AgentToolAuthorization.IsAuthorizedAsync(services, OrchardCorePermissions.ManageDataPipelines))
        {
            return AIToolCallerAuthorization.NotAllowedMessage;
        }

        if (!arguments.TryGetFirstString("name", out var name) || string.IsNullOrWhiteSpace(name))
        {
            return "Nothing was saved: give the new pipeline's name.";
        }

        if (!AgentToolArguments.TryReadJsonArray(arguments, "steps", out var steps) || steps is null || steps.Count == 0)
        {
            return "Nothing was saved: steps must be the list of the pipeline's steps, in the shape getDataPipeline returns.";
        }

        if (!AgentToolArguments.TryReadJsonArray(arguments, "connections", out var connections))
        {
            return "Nothing was saved: connections must be a list.";
        }

        var existing = await DataPipelineStepRoute.ReadAsync(services);

        if (existing is null)
        {
            return "Nothing was saved: the Data Pipelines feature, or Deployment, is off on this site.";
        }

        if (existing.Any(pipeline => string.Equals(DataPipelineStepRoute.Text(pipeline, "Name"), name.Trim(), StringComparison.OrdinalIgnoreCase)))
        {
            return $"Nothing was saved: a pipeline named '{name.Trim()}' already exists. Existing pipelines are changed on their designer page; give the new one another name.";
        }

        var problems = Validate(services, steps, connections ?? []);

        if (problems.Count > 0)
        {
            return $"Nothing was saved: {string.Join(" ", problems)}";
        }

        arguments.TryGetFirstString("description", out var description);
        var enabled = !arguments.TryGetFirst<bool>("enabled", out var isEnabled) || isEnabled;
        var pipelineId = IdGenerator.GenerateId();

        var errors = await RecipeStepRunner.RunAsync(services, DataPipelineStepRoute.StepName, new JsonObject
        {
            ["name"] = DataPipelineStepRoute.StepName,
            ["Pipelines"] = new JsonArray(new JsonObject
            {
                ["PipelineId"] = pipelineId,
#pragma warning disable CA1507 // These are the recipe step's JSON property names, not this tool's Name and Description.
                ["Name"] = name.Trim(),
                ["Description"] = description?.Trim(),
#pragma warning restore CA1507
                ["IsEnabled"] = enabled,
                ["Definition"] = new JsonObject
                {
                    ["Steps"] = steps.DeepClone(),
                    ["Connections"] = (connections ?? []).DeepClone(),
                },
            }),
        });

        if (errors.Count > 0)
        {
            return $"Nothing was saved: {string.Join(" ", errors)}";
        }

        return AgentToolResults.Json(new
        {
            saved = true,
            id = pipelineId,
            name = name.Trim(),
            stepCount = steps.Count,
            connectionCount = connections?.Count ?? 0,
            link = AgentToolLinks.GetAdminPath(services, OrchardCoreFeatureIds.DataPipelines, "Admin", "Index"),
            note = "The pipeline is saved as a draft and does not run until a person reviews and publishes it on its designer page; a published pipeline runs with that person's access.",
        });
    }

    private static List<string> Validate(IServiceProvider services, JsonArray steps, JsonArray connections)
    {
        var problems = new List<string>();
        var stepTypes = services.GetService<IOptions<DataPipelineStepTypeOptions>>()?.Value.StepTypes?.Select(descriptor => descriptor.Name).ToHashSet(StringComparer.Ordinal);
        var ids = new HashSet<string>(StringComparer.Ordinal);

        for (var i = 0; i < steps.Count; i++)
        {
            if (steps[i] is not JsonObject step)
            {
                problems.Add($"steps[{i}] must be an object.");

                continue;
            }

            var stepId = DataPipelineStepRoute.Text(step, "StepId");
            var type = DataPipelineStepRoute.Text(step, "Type");

            if (string.IsNullOrWhiteSpace(stepId) || !ids.Add(stepId))
            {
                problems.Add($"steps[{i}] needs a StepId no other step has.");
            }

            if (string.IsNullOrWhiteSpace(type) || (stepTypes is { Count: > 0 } && !stepTypes.Contains(type)))
            {
                problems.Add($"steps[{i}] has the Type '{type}', which is not a step type of this site; listDataPipelineStepTypes lists them.");
            }
        }

        for (var i = 0; i < connections.Count; i++)
        {
            if (connections[i] is not JsonObject connection ||
                !ids.Contains(DataPipelineStepRoute.Text(connection, "SourceStepId") ?? string.Empty) ||
                !ids.Contains(DataPipelineStepRoute.Text(connection, "TargetStepId") ?? string.Empty))
            {
                problems.Add($"connections[{i}] must join the StepId of two of the steps.");
            }
        }

        return problems;
    }
}
