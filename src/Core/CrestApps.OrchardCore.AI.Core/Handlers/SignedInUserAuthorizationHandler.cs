using CrestApps.Core.AI.Tooling;
using CrestApps.OrchardCore.AI.Access;
using Microsoft.AspNetCore.Authorization;

namespace CrestApps.OrchardCore.AI.Core.Handlers;

/// <summary>
/// Meets the <see cref="SignedInUserRequirement"/> for a user who signed in. An API key and another application are
/// authenticated as well, but nobody's own data belongs to them, so they don't meet it, and neither does an AI service
/// identity.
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
        if (AIToolCallerPrincipal.GetCaller(context.User).Trust == AIToolCallerTrust.User)
        {
            context.Succeed(requirement);
        }

        return Task.CompletedTask;
    }
}
