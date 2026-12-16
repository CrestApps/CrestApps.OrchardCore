using System.Text.Json;
using System.Text.Json.Nodes;
using CrestApps.Core.AI.Extensions;
using CrestApps.OrchardCore.AI.Core;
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

            return WorkflowTaskTools.DescribeRefused(refused);
        }

        if (logger.IsEnabled(LogLevel.Debug))
        {
            logger.LogDebug("AI tool '{ToolName}' completed.", Name);
        }

        return await ProcessRecipeAsync(arguments.Services, recipe, logger, _allowedSteps, cancellationToken);
    }

    // The recipe is read as the import reads it; one that can't be read is left to the import, which refuses it the same way.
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

        return await WorkflowTaskTools.GetRefusedAsync(services, data);
    }
}
