using CrestApps.Core.AI.Models;
using Microsoft.AspNetCore.Authorization;
using Microsoft.Extensions.DependencyInjection;
using OrchardCore.Security;
using OrchardCore.Security.Permissions;

namespace CrestApps.OrchardCore.AI.Core.Handlers;

/// <summary>
/// Maps <see cref="AIPermissions.AccessAIAgent"/>, checked with an agent's name or profile as the resource, to that agent's
/// own permission (<c>Access AI agent - {name}</c>). <see cref="AIPermissions.AccessAnyAIAgent"/> implies both.
/// </summary>
internal sealed class AIAgentAuthorizationHandler : AuthorizationHandler<PermissionRequirement>
{
    private readonly IServiceProvider _serviceProvider;

    private IAuthorizationService _authorizationService;

    /// <summary>
    /// Initializes a new instance of the <see cref="AIAgentAuthorizationHandler"/> class.
    /// </summary>
    /// <param name="serviceProvider">The service provider.</param>
    public AIAgentAuthorizationHandler(IServiceProvider serviceProvider)
    {
        _serviceProvider = serviceProvider;
    }

    /// <inheritdoc/>
    protected override async Task HandleRequirementAsync(AuthorizationHandlerContext context, PermissionRequirement requirement)
    {
        if (context.HasSucceeded || requirement.Permission != AIPermissions.AccessAIAgent)
        {
            return;
        }

        var permission = GetOwnPermission(context.Resource);

        if (permission is null)
        {
            return;
        }

        // Resolved lazily: the authorization service depends on every handler, this one included.
        _authorizationService ??= _serviceProvider.GetRequiredService<IAuthorizationService>();

        if (await _authorizationService.AuthorizeAsync(context.User, permission))
        {
            context.Succeed(requirement);
        }
    }

    /// <summary>
    /// Gets the permission of an agent's own.
    /// </summary>
    /// <param name="resource">The agent, or its name.</param>
    /// <returns>The permission, or <see langword="null"/> when the resource names none.</returns>
    internal static Permission GetOwnPermission(object resource)
    {
        var name = resource is AIProfile profile ? profile.Name : resource as string;

        return string.IsNullOrEmpty(name) ? null : AIPermissions.CreateAIAgentPermission(name);
    }
}
