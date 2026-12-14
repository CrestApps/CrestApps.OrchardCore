using System.Security.Claims;
using System.Text.Json;
using System.Text.Json.Nodes;
using CrestApps.OrchardCore.AI.Core;
using Microsoft.AspNetCore.Routing;
using Microsoft.Extensions.DependencyInjection;
using OrchardCore.DataPipelines.Models;
using OrchardCore.DataPipelines.Services;
using OrchardCore.DataPipelines.Steps;
using OrchardCore.Modules;

namespace CrestApps.OrchardCore.AI.Agent.DataPipelines;

/// <summary>
/// What the data pipeline tools share: the pipeline as the model reads and writes it, without secrets, the checks the
/// designer runs, and the designer's link. The tools work through Orchard Core's <see cref="DataPipelineManager"/> and
/// <see cref="DataPipelineRunManager"/>, as the designer does.
/// </summary>
internal static class DataPipelineToolSupport
{
    /// <summary>
    /// The prefix of the step settings that hold secrets, such as passwords and keys. They are never read or written
    /// from the chat: a person types them in the designer.
    /// </summary>
    public const string SecretPrefix = "Protected";

    /// <summary>
    /// The area of the Data Pipelines module, for its admin links.
    /// </summary>
    public const string Area = "OrchardCore.DataPipelines";

    /// <summary>
    /// Finds a pipeline by id, or by its exact name when no pipeline has that id.
    /// </summary>
    public static async Task<DataPipeline> FindAsync(DataPipelineManager manager, string idOrName)
    {
        if (string.IsNullOrWhiteSpace(idOrName))
        {
            return null;
        }

        var pipeline = await manager.GetAsync(idOrName.Trim());

        if (pipeline is not null)
        {
            return pipeline;
        }

        return (await manager.ListAsync()).FirstOrDefault(candidate => string.Equals(candidate.Name, idOrName.Trim(), StringComparison.OrdinalIgnoreCase));
    }

    /// <summary>
    /// Writes a step as the model reads it: its id, type, title, position and settings, without its secrets.
    /// </summary>
    public static JsonObject ToJson(DataPipelineStep step)
    {
        var node = JsonSerializer.SerializeToNode(step, JOptions.Default) as JsonObject ?? [];

        if (node["Properties"] is JsonObject properties)
        {
            foreach (var settings in properties.Select(entry => entry.Value).OfType<JsonObject>())
            {
                foreach (var secret in settings.Select(entry => entry.Key).Where(IsSecret).ToList())
                {
                    settings.Remove(secret);
                }
            }
        }

        return node;
    }

    /// <summary>
    /// Writes a definition as the model reads it.
    /// </summary>
    public static object ToJson(DataPipelineDefinition definition)
        => new
        {
            steps = (definition?.Steps ?? []).Select(ToJson).ToArray(),
            connections = (definition?.Connections ?? []).Select(connection => new
            {
                connection.SourceStepId,
                connection.SourcePort,
                connection.TargetStepId,
                connection.TargetPort,
            }).ToArray(),
        };

    /// <summary>
    /// Reads the steps and connections the model gives. A step keeps the secrets of the step with its id and type in the
    /// current definition, since the model never sees them.
    /// </summary>
    /// <returns>The definition, or the problems that stop it.</returns>
    public static (DataPipelineDefinition Definition, List<string> Problems) ReadDefinition(IServiceProvider services, JsonArray steps, JsonArray connections, DataPipelineDefinition current)
    {
        var problems = new List<string>();
        var definition = new DataPipelineDefinition { Steps = [], Connections = [] };
        var stepTypes = services.GetService<IDataPipelineStepTypeManager>();
        var ids = new HashSet<string>(StringComparer.Ordinal);

        for (var i = 0; i < steps.Count; i++)
        {
            if (steps[i] is not JsonObject node)
            {
                problems.Add($"steps[{i}] must be an object.");

                continue;
            }

            if (HasSecret(node))
            {
                problems.Add($"steps[{i}] gives a password or key; secrets are typed on the pipeline's designer page, never in the chat.");

                continue;
            }

            DataPipelineStep step;

            try
            {
                step = node.Deserialize<DataPipelineStep>(JOptions.Default);
            }
            catch (JsonException exception)
            {
                problems.Add($"steps[{i}] can't be read: {exception.Message}");

                continue;
            }

            if (string.IsNullOrWhiteSpace(step?.StepId) || !ids.Add(step.StepId))
            {
                problems.Add($"steps[{i}] needs a StepId no other step has.");

                continue;
            }

            if (string.IsNullOrWhiteSpace(step.Type) || stepTypes?.GetDescriptor(step.Type) is null)
            {
                problems.Add($"steps[{i}] has the Type '{step.Type}', which is not a step type of this site; listDataPipelineStepTypes lists them.");

                continue;
            }

            KeepSecrets(step, current?.FindStep(step.StepId));
            definition.Steps.Add(step);
        }

        for (var i = 0; i < connections.Count; i++)
        {
            if (connections[i] is not JsonObject node)
            {
                problems.Add($"connections[{i}] must be an object.");

                continue;
            }

            var connection = new DataPipelineConnection
            {
                SourceStepId = Text(node, "SourceStepId"),
                SourcePort = Text(node, "SourcePort"),
                TargetStepId = Text(node, "TargetStepId"),
                TargetPort = Text(node, "TargetPort"),
            };

            if (!ids.Contains(connection.SourceStepId ?? string.Empty) || !ids.Contains(connection.TargetStepId ?? string.Empty)
                || string.IsNullOrWhiteSpace(connection.SourcePort) || string.IsNullOrWhiteSpace(connection.TargetPort))
            {
                problems.Add($"connections[{i}] must join an output port of one step to an input port of another, by StepId and port name.");

                continue;
            }

            definition.Connections.Add(connection);
        }

        return (definition, problems);
    }

    /// <summary>
    /// Checks a definition as the designer does before it publishes or runs it.
    /// </summary>
    public static Task<DataPipelineAnalysis> AnalyzeAsync(IServiceProvider services, DataPipelineDefinition definition, ClaimsPrincipal user, CancellationToken cancellationToken)
        => services.GetRequiredService<DataPipelineAnalyzer>().AnalyzeAsync(definition, user, services, cancellationToken);

    /// <summary>
    /// Writes the issues of a check: errors block publishing and running, warnings don't.
    /// </summary>
    public static object[] Issues(IEnumerable<DataPipelineIssue> issues)
        => [.. (issues ?? []).Select(issue => new
        {
            severity = issue.Severity.ToString(),
            stepId = issue.StepId,
            message = issue.Message,
        })];

    /// <summary>
    /// Gets the link of a pipeline's designer page.
    /// </summary>
    public static string DesignerLink(IServiceProvider services, string pipelineId)
        => AgentToolLinks.GetAdminPath(services, Area, "Admin", "Edit", new RouteValueDictionary { ["pipelineId"] = pipelineId });

    /// <summary>
    /// Gets the link of a run's page.
    /// </summary>
    public static string RunLink(IServiceProvider services, string runId)
        => AgentToolLinks.GetAdminPath(services, Area, "Admin", "Run", new RouteValueDictionary { ["runId"] = runId });

    /// <summary>
    /// Gets whether a setting holds a secret.
    /// </summary>
    public static bool IsSecret(string settingName)
        => settingName?.StartsWith(SecretPrefix, StringComparison.OrdinalIgnoreCase) == true;

    /// <summary>
    /// Reads a text property.
    /// </summary>
    public static string Text(JsonObject node, string name)
        => Find(node, name) is JsonValue value && value.TryGetValue<string>(out var text) ? text : null;

    // A step is read with names in any case (JOptions.Default), so its settings are looked for in any case too: a secret
    // under "properties" must be refused as one under "Properties" is.
    private static bool HasSecret(JsonObject step)
        => Find(step, "Properties") is JsonObject properties
            && properties.Select(entry => entry.Value).OfType<JsonObject>().Any(settings => settings.Any(entry => IsSecret(entry.Key) && entry.Value is not null));

    private static JsonNode Find(JsonObject node, string name)
        => node[name] ?? node.FirstOrDefault(entry => string.Equals(entry.Key, name, StringComparison.OrdinalIgnoreCase)).Value;

    private static void KeepSecrets(DataPipelineStep step, DataPipelineStep current)
    {
        if (current is null || !string.Equals(current.Type, step.Type, StringComparison.Ordinal) || current.Properties is null)
        {
            return;
        }

        foreach (var (settingsName, settingsNode) in current.Properties)
        {
            if (settingsNode is not JsonObject currentSettings)
            {
                continue;
            }

            foreach (var (name, value) in currentSettings.Where(entry => IsSecret(entry.Key) && entry.Value is not null).ToList())
            {
                if (step.Properties[settingsName] is not JsonObject settings)
                {
                    settings = [];
                    step.Properties[settingsName] = settings;
                }

                settings[name] = value.DeepClone();
            }
        }
    }
}
