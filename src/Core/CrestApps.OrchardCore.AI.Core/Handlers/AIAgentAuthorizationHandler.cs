using CrestApps.Core.AI.Models;
using Microsoft.AspNetCore.Authorization;
using Microsoft.Extensions.DependencyInjection;
using OrchardCore.Security;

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

        var agentName = context.Resource switch
        {
            string name => name,
            AIProfile profile => profile.Name,
            _ => null,
        };

        if (string.IsNullOrEmpty(agentName))
        {
            return;
        }

        // Resolved lazily: the authorization service depends on every handler, this one included.
        _authorizationService ??= _serviceProvider.GetRequiredService<IAuthorizationService>();

        if (await _authorizationService.AuthorizeAsync(context.User, AIPermissions.CreateAIAgentPermission(agentName)))
        {
            context.Succeed(requirement);
        }
    }
}
