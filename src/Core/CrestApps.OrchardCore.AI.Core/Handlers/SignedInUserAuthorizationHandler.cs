using CrestApps.OrchardCore.AI.Access;
using CrestApps.OrchardCore.AI.Core.ApiKeys;
using Microsoft.AspNetCore.Authorization;

namespace CrestApps.OrchardCore.AI.Core.Handlers;

/// <summary>
/// Meets the <see cref="SignedInUserRequirement"/> for a user who signed in. An API key and another application are
/// authenticated as well, but nobody's own data belongs to them, so they don't meet it.
/// </summary>
public sealed class SignedInUserAuthorizationHandler : AuthorizationHandler<SignedInUserRequirement>
{
    /// <summary>
    /// Finds out whether the caller is a signed-in user.
    /// </summary>
    /// <param name="context">The authorization context.</param>
    /// <param name="requirement">The requirement.</param>
    /// <returns>A completed task.</returns>
    protected override Task HandleRequirementAsync(AuthorizationHandlerContext context, SignedInUserRequirement requirement)
    {
        if (context.User?.Identity?.IsAuthenticated == true && !AIApiKeys.IsApplication(context.User))
        {
            context.Succeed(requirement);
        }

        return Task.CompletedTask;
    }
}
