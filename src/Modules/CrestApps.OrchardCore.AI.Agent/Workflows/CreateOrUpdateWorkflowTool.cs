using System.Text.Json;
using System.Text.Json.Nodes;
using CrestApps.Core.AI.Extensions;
using CrestApps.Core.AI.Models;
using CrestApps.Core.AI.Tooling;
using CrestApps.OrchardCore.AI.Core;
using CrestApps.OrchardCore.AI.Core.Services;
using CrestApps.OrchardCore.AI.Core.Workflows;
using Microsoft.Extensions.AI;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.Logging;
using OrchardCore.Deployment;
using OrchardCore.Security.Permissions;

namespace CrestApps.OrchardCore.AI.Agent.Workflows;

/// <summary>
/// Represents the create or update workflow tool.
/// </summary>
public sealed class CreateOrUpdateWorkflowTool : ImportRecipeBaseTool
{
    public const string TheName = "createOrUpdateWorkflow";

    public override string Name => TheName;

    // A recipe runs every step it carries, so the narrower permission is held to the workflow step: without the list,
    // ManageWorkflows would import a Roles, Users or settings step too.
    private static readonly string[] _allowedSteps = ["WorkflowType"];

    protected override Permission RequiredPermission => OrchardCorePermissions.ManageWorkflows;

    public override string Description => "Creates or updates a workflow types.";

    protected override async ValueTask<object> InvokeCoreAsync(AIFunctionArguments arguments, CancellationToken cancellationToken)
    {
        ArgumentNullException.ThrowIfNull(arguments);
        ArgumentNullException.ThrowIfNull(arguments.Services);

        // Recipe import gate (review of PR 1334, F1 and F5): the recipe is imported as the JSON import of the Deployment
        // admin imports one, so the caller needs that page's permission as well as the right to manage workflows. The
        // steps are held to workflow types below as well.
        if (!await IsCallerAuthorizedAsync(arguments.Services) ||
            !await AgentToolAuthorization.IsAuthorizedAsync(arguments.Services, DeploymentPermissions.Import))
        {
            return AIToolCallerAuthorization.NotAllowedMessage;
        }

        var logger = arguments.Services.GetRequiredService<ILogger<CreateOrUpdateWorkflowTool>>();

        if (logger.IsEnabled(LogLevel.Debug))
        {
            logger.LogDebug("AI tool '{ToolName}' invoked.", Name);
        }

        if (!arguments.TryGetFirstString("recipe", out var recipe))
        {
            logger.LogWarning("AI tool '{ToolName}' missing required argument '{ArgumentName}'.", Name, "recipe");

            return MissingArgument();
        }

        // SEC-A3: the workflow editor lets a user give an AI completion task only the tools and tool instances they may use.
        // This tool needs ManageWorkflows, not ManageRecipes, so the recipe it imports is held to the same rule.
        if (await GetRefusedTaskToolsAsync(arguments.Services, recipe) is { Count: > 0 } refused)
        {
            logger.LogWarning("AI tool '{ToolName}' refused a workflow whose AI completion task names tools or tool instances the caller may not use.", Name);

            return $"You may not give an AI completion task these tools: {string.Join(", ", refused)}.";
        }

        if (logger.IsEnabled(LogLevel.Debug))
        {
            logger.LogDebug("AI tool '{ToolName}' completed.", Name);
        }

        return await ProcessRecipeAsync(arguments.Services, recipe, logger, _allowedSteps, cancellationToken);
    }

    // The tools and tool instances an AI completion task of the recipe names (its interaction's ToolNames and
    // Properties.AIToolInstanceMetadata.ToolInstanceNames, wherever the activity sits) that the caller may not use. The
    // recipe is read as the import reads it; one that can't be read is left to the import, which refuses it the same way.
    private static async Task<IReadOnlyList<string>> GetRefusedTaskToolsAsync(IServiceProvider services, string recipe)
    {
        JsonNode data;

        try
        {
            data = JsonSerializer.Deserialize<JsonNode>(recipe, RecipeSerializerOptions);
        }
        catch (JsonException)
        {
            return [];
        }

        var toolNames = new List<string>();
        var instanceNames = new List<string>();
        CollectInteractionToolNames(data, toolNames, instanceNames);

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
