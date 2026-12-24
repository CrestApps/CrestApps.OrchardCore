using System.Security.Claims;
using CrestApps.Core.AI;
using CrestApps.Core.AI.Tooling;
using CrestApps.Core.Services;
using CrestApps.OrchardCore.AI.Access;
using Microsoft.AspNetCore.Authorization;
using Microsoft.Extensions.Options;

namespace CrestApps.OrchardCore.AI.Core.Services;

/// <summary>
/// Decides which AI tools a user may pick, on a profile, a template, a chat interaction, the MCP server or WebMCP. A user
/// may pick a tool CrestApps.Core's access gate would offer them, so the editors and the runtime follow the same rule.
/// Which tools a request is offered, and whether each call runs, is the gate's decision alone.
/// </summary>
/// <remarks>
/// <see cref="AIPermissions.AccessAnyAITool"/> picks every tool: it is a permission of the editors, never a reason a call
/// runs. A tool that declares no rule yet still needs its own <c>AccessAITool_{name}</c> permission. A tool instance
/// follows its own rule: its <c>AccessAITool_{name}</c> permission only while the rule names no other. A tool whose policy names no permission can't say who may pick it, so only
/// <see cref="AIPermissions.AccessAnyAITool"/> picks it.
/// </remarks>
public sealed class OrchardCoreAIToolAccessEvaluator : IAIToolAccessEvaluator
{
    private readonly IAuthorizationService _authorizationService;
    private readonly IAIToolAccessGate _accessGate;
    private readonly AIToolDefinitionOptions _toolDefinitions;
    private readonly IEnumerable<ISourceCatalog<AIToolInstance>> _instanceCatalogs;
    private readonly AIOptions _aiOptions;

    /// <summary>
    /// Initializes a new instance of the <see cref="OrchardCoreAIToolAccessEvaluator"/> class.
    /// </summary>
    /// <param name="authorizationService">The authorization service.</param>
    /// <param name="accessGate">The access gate, which decides whether a tool is offered to a caller.</param>
    /// <param name="toolDefinitions">The registered tools, which hold the rule of each one.</param>
    /// <param name="instanceCatalogs">The tool instances catalogs, which is empty while the tool instances feature is off.</param>
    /// <param name="aiOptions">The AI options, which hold what each tool instance source requires.</param>
    public OrchardCoreAIToolAccessEvaluator(
        IAuthorizationService authorizationService,
        IAIToolAccessGate accessGate,
        IOptions<AIToolDefinitionOptions> toolDefinitions,
        IEnumerable<ISourceCatalog<AIToolInstance>> instanceCatalogs,
        IOptions<AIOptions> aiOptions)
    {
        _authorizationService = authorizationService;
        _accessGate = accessGate;
        _toolDefinitions = toolDefinitions.Value;
        _instanceCatalogs = instanceCatalogs;
        _aiOptions = aiOptions.Value;
    }

    /// <summary>
    /// Determines whether a user may pick a tool.
    /// </summary>
    /// <param name="user">The user.</param>
    /// <param name="toolName">The name of the tool.</param>
    /// <returns><see langword="true"/> when the user may pick the tool.</returns>
    public async Task<bool> IsAuthorizedAsync(ClaimsPrincipal user, string toolName)
    {
        if (!_toolDefinitions.TryGetTool(toolName, out var definition))
        {
            if (await FindInstanceAsync(toolName) is { } instance)
            {
                return await IsInstanceAuthorizedAsync(user, instance, toolName);
            }

            return await _authorizationService.AuthorizeAsync(user, AIPermissions.AccessAITool, toolName as object);
        }

        if (definition.AccessRule is not { } rule)
        {
            return await _authorizationService.AuthorizeAsync(user, AIPermissions.AccessAITool, toolName as object);
        }

        if (rule.IsAnonymousSafe)
        {
            // A tool anyone may call that asks for approval sends or changes something, so picking it takes its own permission.
            return !definition.RequiresApproval ||
                (user is not null &&
                (await _authorizationService.AuthorizeAsync(user, AIPermissions.AccessAnyAITool) ||
                await _authorizationService.AuthorizeAsync(user, AIPermissions.AccessAITool, toolName as object)));
        }

        if (user is null)
        {
            return false;
        }

        if (await _authorizationService.AuthorizeAsync(user, AIPermissions.AccessAnyAITool))
        {
            return true;
        }

        // There is no call to run a policy on yet. A policy that names no permission can't say who may pick its tool.
        if (rule.PolicyType is not null && !typeof(AIToolPermissionPolicyBase).IsAssignableFrom(rule.PolicyType))
        {
            return false;
        }

        return await _accessGate.CanOfferAsync(AIToolAccessSubject.ForDefinition(definition), AIToolCallerPrincipal.GetCaller(user));
    }

    private async Task<AIToolInstance> FindInstanceAsync(string functionName)
    {
        // The last registration wins when the container resolves a single catalog, so the same one is used here.
        var catalog = _instanceCatalogs.LastOrDefault();

        if (catalog is null || string.IsNullOrEmpty(functionName))
        {
            return null;
        }

        return (await catalog.GetAllAsync()).FirstOrDefault(instance =>
            string.Equals(instance.GetFunctionName(), functionName, StringComparison.OrdinalIgnoreCase));
    }

    private async Task<bool> IsInstanceAuthorizedAsync(ClaimsPrincipal user, AIToolInstance instance, string functionName)
    {
        if (user is null)
        {
            return false;
        }

        if (await _authorizationService.AuthorizeAsync(user, AIPermissions.AccessAnyAITool))
        {
            return true;
        }

        // The instance's rule decides, as it does for every call: its own permission only while the rule names no other,
        // the permissions it names, signed-in users or anyone.
        return await _accessGate.CanOfferAsync(_aiOptions.CreateToolInstanceSubject(instance, functionName), AIToolCallerPrincipal.GetCaller(user));
    }
}
