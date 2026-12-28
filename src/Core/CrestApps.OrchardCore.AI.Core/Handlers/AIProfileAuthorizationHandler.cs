using CrestApps.Core.AI.Models;
using Microsoft.AspNetCore.Authorization;
using Microsoft.Extensions.DependencyInjection;
using OrchardCore.Security;
using OrchardCore.Security.Permissions;

namespace CrestApps.OrchardCore.AI.Core.Handlers;

/// <summary>
/// Handles events for AI profile authorization.
/// </summary>
public sealed class AIProfileAuthorizationHandler : AuthorizationHandler<PermissionRequirement>
{
    private readonly IServiceProvider _serviceProvider;

    private IAuthorizationService _authorizationService;

    /// <summary>
    /// Initializes a new instance of the <see cref="AIProfileAuthorizationHandler"/> class.
    /// </summary>
    /// <param name="serviceProvider">The service provider.</param>
    public AIProfileAuthorizationHandler(IServiceProvider serviceProvider)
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

        if (context.Resource is null)
        {
            return;
        }

        if (requirement.Permission != AIPermissions.QueryAnyAIProfile)
        {
            return;
        }

        var permission = GetOwnPermission(context.Resource);

        if (permission is null)
        {
            return;
        }

        _authorizationService ??= _serviceProvider.GetService<IAuthorizationService>();

        if (await _authorizationService.AuthorizeAsync(context.User, permission))
        {
            context.Succeed(requirement);
        }
    }

    /// <summary>
    /// Gets the permission of a profile's own.
    /// </summary>
    /// <param name="resource">The profile, or its name.</param>
    /// <returns>The permission, or <see langword="null"/> when the resource names none.</returns>
    internal static Permission GetOwnPermission(object resource)
    {
        var name = GetProfileName(resource);

        return string.IsNullOrEmpty(name) ? null : AIPermissions.CreateProfilePermission(name);
    }

    private static string GetProfileName(object resource)
    {
        var profile = resource as AIProfile;

        if (profile is not null)
        {
            return profile.Name;
        }

        return resource as string;
    }
}
