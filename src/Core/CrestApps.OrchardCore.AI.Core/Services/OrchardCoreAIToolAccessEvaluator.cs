using System.Security.Claims;
using CrestApps.Core.AI.Tooling;
using CrestApps.OrchardCore.AI.Access;
using Microsoft.AspNetCore.Authorization;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.Options;

namespace CrestApps.OrchardCore.AI.Core.Services;

/// <summary>
/// Decides which AI tools a user may pick, on a profile, a template, a chat interaction, the MCP server or WebMCP. It
/// follows the rule the tool declares, so a user may pick the tools they may call. It also decides which of the tools saved
/// on a chat interaction its caller gets.
/// </summary>
/// <remarks>
/// <see cref="AIPermissions.AccessAnyAITool"/> picks every tool. A tool that declares no rule yet, and a tool instance, which
/// has none, still need their own <c>AccessAITool_{name}</c> permission. Whether a call runs is decided later, by the rule.
/// </remarks>
public sealed class OrchardCoreAIToolAccessEvaluator : IAIToolAccessEvaluator
{
    private readonly IAuthorizationService _authorizationService;
    private readonly IServiceProvider _serviceProvider;
    private readonly AIToolDefinitionOptions _toolDefinitions;

    /// <summary>
    /// Initializes a new instance of the <see cref="OrchardCoreAIToolAccessEvaluator"/> class.
    /// </summary>
    /// <param name="authorizationService">The authorization service.</param>
    /// <param name="serviceProvider">The service provider, which creates the policies of the tools.</param>
    /// <param name="toolDefinitions">The registered tools, which hold the rule of each one.</param>
    public OrchardCoreAIToolAccessEvaluator(
        IAuthorizationService authorizationService,
        IServiceProvider serviceProvider,
        IOptions<AIToolDefinitionOptions> toolDefinitions)
    {
        _authorizationService = authorizationService;
        _serviceProvider = serviceProvider;
        _toolDefinitions = toolDefinitions.Value;
    }

    /// <summary>
    /// Determines whether a user may pick a tool.
    /// </summary>
    /// <param name="user">The user.</param>
    /// <param name="toolName">The name of the tool, or the function name of a tool instance.</param>
    /// <returns><see langword="true"/> when the user may pick it.</returns>
    public async Task<bool> IsAuthorizedAsync(ClaimsPrincipal user, string toolName)
    {
        if (!_toolDefinitions.TryGetTool(toolName, out var definition) || definition.AccessRule is not { } rule)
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

        if (rule.Requirement is not null)
        {
            return (await _authorizationService.AuthorizeAsync(user, resource: null, rule.Requirement)).Succeeded;
        }

        // There is no call to run the policy on yet. A policy that names no permission can't say who may pick its tool.
        return ActivatorUtilities.GetServiceOrCreateInstance(_serviceProvider, rule.PolicyType) is AIToolPermissionPolicy policy &&
            await policy.CanOfferAsync(user);
    }
}
