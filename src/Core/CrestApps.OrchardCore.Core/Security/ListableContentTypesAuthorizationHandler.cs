using Microsoft.AspNetCore.Authorization;
using OrchardCore.Security;
using OrchardCore.Security.Permissions;

namespace CrestApps.OrchardCore.Core.Security;

/// <summary>
/// Grants a permission to search records of several content types to whoever may list one of the types. The search itself
/// still has to leave out the other types, with <see cref="ListableContentTypes.GetListableTypesAsync"/>.
/// </summary>
public abstract class ListableContentTypesAuthorizationHandler : AuthorizationHandler<PermissionRequirement>
{
    private readonly Permission _permission;
    private readonly Lazy<IAuthorizationService> _authorizationService;

    /// <summary>
    /// Initializes a new instance of the <see cref="ListableContentTypesAuthorizationHandler"/> class.
    /// </summary>
    /// <param name="permission">The permission to grant.</param>
    /// <param name="authorizationService">The authorization service, which asks the handlers itself and so is made late.</param>
    protected ListableContentTypesAuthorizationHandler(
        Permission permission,
        Lazy<IAuthorizationService> authorizationService)
    {
        _permission = permission;
        _authorizationService = authorizationService;
    }

    /// <summary>
    /// Gets the names of the content types that are searched.
    /// </summary>
    /// <returns>The names of the types.</returns>
    protected abstract Task<IEnumerable<string>> GetContentTypesAsync();

    /// <inheritdoc/>
    protected override async Task HandleRequirementAsync(AuthorizationHandlerContext context, PermissionRequirement requirement)
    {
        if (context.HasSucceeded || !string.Equals(requirement.Permission.Name, _permission.Name, StringComparison.Ordinal))
        {
            return;
        }

        if ((await _authorizationService.Value.GetListableTypesAsync(context.User, await GetContentTypesAsync())).Length > 0)
        {
            context.Succeed(requirement);
        }
    }
}
