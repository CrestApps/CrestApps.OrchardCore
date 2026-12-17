using System.Security.Claims;
using CrestApps.OrchardCore.ContactCenter.Core.Services;
using Microsoft.AspNetCore.Authorization;
using Microsoft.Extensions.DependencyInjection;

namespace CrestApps.OrchardCore.ContactCenter.AI;

/// <summary>
/// The supervisor intervention service the AI tools use to act on another agent: the same
/// <see cref="ContactCenterSupervisorInterventionService"/> as the live dashboard, without its permission and
/// supervised-queue checks. The tools check no permission; whoever may use the AI profile may use them. The person using
/// the AI is still recorded as the supervisor who acted.
/// </summary>
internal static class SupervisorInterventionToolService
{
    /// <summary>
    /// Gets the service for one tool invocation: the site's <see cref="ContactCenterSupervisorInterventionService"/> is
    /// replaced by one without the permission and queue checks; any other registered implementation is used as it is.
    /// </summary>
    /// <param name="services">The services of the tool invocation.</param>
    /// <returns>The supervisor intervention service.</returns>
    public static IContactCenterSupervisorInterventionService Create(IServiceProvider services)
    {
        var registered = services.GetRequiredService<IContactCenterSupervisorInterventionService>();

        return registered is ContactCenterSupervisorInterventionService
            ? ActivatorUtilities.CreateInstance<ContactCenterSupervisorInterventionService>(services, new AllowAll(), new AllQueues())
            : registered;
    }

    private sealed class AllowAll : IAuthorizationService
    {
        public Task<AuthorizationResult> AuthorizeAsync(ClaimsPrincipal user, object resource, IEnumerable<IAuthorizationRequirement> requirements)
            => Task.FromResult(AuthorizationResult.Success());

        public Task<AuthorizationResult> AuthorizeAsync(ClaimsPrincipal user, object resource, string policyName)
            => Task.FromResult(AuthorizationResult.Success());
    }

    private sealed class AllQueues : ISupervisorQueueAuthorizationService
    {
        public Task<bool> IsAuthorizedAsync(ClaimsPrincipal principal, string userId, string queueId, CancellationToken cancellationToken = default)
            => Task.FromResult(true);
    }
}
