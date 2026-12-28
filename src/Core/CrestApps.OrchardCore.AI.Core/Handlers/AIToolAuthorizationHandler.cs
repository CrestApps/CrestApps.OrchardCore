using CrestApps.Core.AI.Tooling;
using Microsoft.AspNetCore.Authorization;
using Microsoft.Extensions.AI;
using Microsoft.Extensions.DependencyInjection;
using OrchardCore.Security;
using OrchardCore.Security.Permissions;

namespace CrestApps.OrchardCore.AI.Core.Handlers;

/// <summary>
/// Authorization handler for AI tool access control.
/// Handles Permission #2 (AccessAITool) and maps it to Permission #3 (per-tool permissions).
/// </summary>
public sealed class AIToolAuthorizationHandler : AuthorizationHandler<PermissionRequirement>
{
    private readonly IServiceProvider _serviceProvider;

    private IAuthorizationService _authorizationService;

    /// <summary>
    /// Initializes a new instance of the <see cref="AIToolAuthorizationHandler"/> class.
    /// </summary>
    /// <param name="serviceProvider">The service provider.</param>
    public AIToolAuthorizationHandler(IServiceProvider serviceProvider)
    {
        _serviceProvider = serviceProvider;
    }

    protected override async Task HandleRequirementAsync(AuthorizationHandlerContext context, PermissionRequirement requirement)
    {
        if (context.HasSucceeded)
        {
            // This handler is not revoking any pre-existing grants.

            return;
        }

        // Resource must be provided (AI tool name or instance ID)

        if (context.Resource is null)
        {
            return;
        }

        // Only handle AccessAITool permission (Permission #2)

        if (requirement.Permission != AIPermissions.AccessAITool)
        {
            return;
        }

        var toolPermission = GetOwnPermission(context.Resource);

        if (toolPermission is null)
        {
            return;
        }

        _authorizationService ??= _serviceProvider.GetService<IAuthorizationService>();

        // Check the specific tool permission (Permission #3)
        // Note: AccessAnyAITool is implied by the permission hierarchy and will be automatically checked
        if (await _authorizationService.AuthorizeAsync(context.User, toolPermission))
        {
            context.Succeed(requirement);
        }
    }

    /// <summary>
    /// Gets the permission of a tool's own.
    /// </summary>
    /// <param name="resource">The tool, its definition, or its name.</param>
    /// <returns>The permission, or <see langword="null"/> when the resource names none.</returns>
    internal static Permission GetOwnPermission(object resource)
    {
        var name = GetToolIdentifier(resource);

        return string.IsNullOrEmpty(name) ? null : AIPermissions.CreateAIToolPermission(name);
    }

    private static string GetToolIdentifier(object resource)
    {
        // Resource can be a string (tool name or instance ID)

        if (resource is string toolIdentifier)
        {
            return toolIdentifier;
        }

        if (resource is AIToolDefinitionEntry entry)
        {
            return entry.Name;
        }

        // Resource can also be an AITool instance

        if (resource is AITool aiTool)
        {
            return aiTool.Name;
        }

        return null;
    }
}
