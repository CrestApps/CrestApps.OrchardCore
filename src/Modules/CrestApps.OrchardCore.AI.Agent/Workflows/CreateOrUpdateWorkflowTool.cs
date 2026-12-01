using System.Text.Json;
using System.Text.Json.Nodes;
using CrestApps.Core.AI.Extensions;
using CrestApps.Core.AI.Models;
using CrestApps.Core.AI.Tooling;
using CrestApps.OrchardCore.AI.Core;
using CrestApps.OrchardCore.AI.Core.Workflows;
using Microsoft.Extensions.AI;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.Logging;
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

        if (!await AIToolCallerAuthorization.IsAuthorizedForToolAsync(arguments.Services, Name))
        {
            return AIToolCallerAuthorization.NotAllowedMessage;
        }

        if (!await IsCallerAuthorizedAsync(arguments.Services))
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

        // SEC-A3: the workflow editor lets a user give an AI completion task only the tools they may use. This tool needs
        // ManageWorkflows, not ManageRecipes, so the recipe it imports is held to the same rule.
        if (await GetRefusedTaskToolsAsync(arguments.Services, recipe) is { Count: > 0 } refused)
        {
            logger.LogWarning("AI tool '{ToolName}' refused a workflow whose AI completion task names tools the caller may not use.", Name);

            return $"You may not give an AI completion task these tools: {string.Join(", ", refused)}.";
        }

        if (logger.IsEnabled(LogLevel.Debug))
        {
            logger.LogDebug("AI tool '{ToolName}' completed.", Name);
        }

        return await ProcessRecipeAsync(arguments.Services, recipe, logger, _allowedSteps, cancellationToken);
    }

    // The tools an AI completion task of the recipe names (its interaction's ToolNames, wherever the activity sits) that
    // the caller may not use. The recipe is read as the import reads it; one that can't be read is left to the import,
    // which refuses it the same way.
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
        CollectInteractionToolNames(data, toolNames);

        if (toolNames.Count == 0)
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

        return refused;
    }

    private static void CollectInteractionToolNames(JsonNode node, List<string> toolNames)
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
                            if (string.Equals(member, nameof(ChatInteraction.ToolNames), StringComparison.OrdinalIgnoreCase) && names is JsonArray array)
                            {
                                toolNames.AddRange(array.Select(name => name is JsonValue text && text.TryGetValue<string>(out var toolName) ? toolName : null).Where(name => !string.IsNullOrWhiteSpace(name)));
                            }
                        }
                    }

                    CollectInteractionToolNames(value, toolNames);
                }

                break;

            case JsonArray array:
                foreach (var item in array)
                {
                    CollectInteractionToolNames(item, toolNames);
                }

                break;
        }
    }
}
