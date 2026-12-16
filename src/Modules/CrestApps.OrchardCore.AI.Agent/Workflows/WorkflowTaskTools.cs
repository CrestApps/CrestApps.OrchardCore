using System.Text.Json.Nodes;
using CrestApps.Core.AI.Models;
using CrestApps.Core.AI.Tooling;
using CrestApps.OrchardCore.AI.Core;
using CrestApps.OrchardCore.AI.Core.Services;
using CrestApps.OrchardCore.AI.Core.Workflows;
using Microsoft.Extensions.DependencyInjection;

namespace CrestApps.OrchardCore.AI.Agent.Workflows;

/// <summary>
/// Holds every tool that writes a workflow to the rule of the workflow editor: a person gives an AI completion task only
/// the tools and tool instances they may use themselves, since the task uses them for whoever starts the workflow.
/// </summary>
internal static class WorkflowTaskTools
{
    /// <summary>
    /// Finds the tools and tool instances the AI completion tasks in a workflow's JSON name (the interaction's
    /// <c>ToolNames</c> and <c>Properties.AIToolInstanceMetadata.ToolInstanceNames</c>, wherever the activity sits) that the
    /// caller may not use.
    /// </summary>
    /// <param name="services">The services of the tool invocation.</param>
    /// <param name="workflow">The recipe or the operations that hold the activities.</param>
    /// <returns>The names that are refused; empty when the caller may use them all.</returns>
    public static async Task<IReadOnlyList<string>> GetRefusedAsync(IServiceProvider services, JsonNode workflow)
    {
        var toolNames = new List<string>();
        var instanceNames = new List<string>();
        CollectInteractionToolNames(workflow, toolNames, instanceNames);

        if (toolNames.Count == 0 && instanceNames.Count == 0)
        {
            return [];
        }

        var caller = AIToolCallerAuthorization.GetCaller(services);
        var evaluator = services.GetService<IAIToolAccessEvaluator>();
        var refused = new List<string>();

        foreach (var toolName in toolNames.Distinct(StringComparer.OrdinalIgnoreCase))
        {
            if (caller is null || evaluator is null || !await evaluator.IsAuthorizedAsync(caller, toolName))
            {
                refused.Add(toolName);
            }
        }

        if (instanceNames.Count > 0)
        {
            // As the editor offers them: the stored instances whose function the caller may use. A name that isn't one of
            // them, a missing instance included, is refused rather than left for the task to drop at run time.
            var accessible = caller is not null && services.GetService<IAIToolInstanceAccessor>() is { } instanceAccessor
                ? (await instanceAccessor.GetAccessibleInstancesAsync(caller)).Select(instance => instance.Name).ToHashSet(StringComparer.OrdinalIgnoreCase)
                : [];

            refused.AddRange(instanceNames.Distinct(StringComparer.OrdinalIgnoreCase).Where(name => !accessible.Contains(name)));
        }

        return refused;
    }

    /// <summary>
    /// Says which tools were refused.
    /// </summary>
    /// <param name="refused">The refused names.</param>
    public static string DescribeRefused(IReadOnlyList<string> refused)
        => $"You may not give an AI completion task these tools: {string.Join(", ", refused)}.";

    private static void CollectInteractionToolNames(JsonNode node, List<string> toolNames, List<string> instanceNames)
    {
        switch (node)
        {
            case JsonObject json:
                foreach (var (key, value) in json)
                {
                    if (string.Equals(key, nameof(AICompletionWithConfigTask.Interaction), StringComparison.OrdinalIgnoreCase) && value is JsonObject interaction)
                    {
                        foreach (var (member, names) in interaction)
                        {
                            if (string.Equals(member, nameof(ChatInteraction.ToolNames), StringComparison.OrdinalIgnoreCase))
                            {
                                toolNames.AddRange(Strings(names));
                            }
                            else if (string.Equals(member, nameof(ChatInteraction.Properties), StringComparison.OrdinalIgnoreCase) && names is JsonObject properties)
                            {
                                foreach (var (metadataName, metadata) in properties)
                                {
                                    if (string.Equals(metadataName, nameof(AIToolInstanceMetadata), StringComparison.OrdinalIgnoreCase) && metadata is JsonObject instances)
                                    {
                                        foreach (var (instancesMember, instanceList) in instances)
                                        {
                                            if (string.Equals(instancesMember, nameof(AIToolInstanceMetadata.ToolInstanceNames), StringComparison.OrdinalIgnoreCase))
                                            {
                                                instanceNames.AddRange(Strings(instanceList));
                                            }
                                        }
                                    }
                                }
                            }
                        }
                    }

                    CollectInteractionToolNames(value, toolNames, instanceNames);
                }

                break;

            case JsonArray array:
                foreach (var item in array)
                {
                    CollectInteractionToolNames(item, toolNames, instanceNames);
                }

                break;
        }
    }

    private static IEnumerable<string> Strings(JsonNode node)
        => node is JsonArray array
            ? array.Select(name => name is JsonValue text && text.TryGetValue<string>(out var value) ? value : null).Where(name => !string.IsNullOrWhiteSpace(name))
            : [];
}
