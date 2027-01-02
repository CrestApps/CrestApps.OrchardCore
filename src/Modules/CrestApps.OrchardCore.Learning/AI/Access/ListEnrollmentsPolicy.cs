using System.Security.Claims;
using CrestApps.Core.AI.Tooling;
using CrestApps.OrchardCore.AI.Access;
using Microsoft.AspNetCore.Authorization;
using OrchardCore.Security.Permissions;

namespace CrestApps.OrchardCore.Learning.AI.Access;

/// <summary>
/// Lets someone list enrollments who may see all of them, or those of the courses they teach. The list itself holds only
/// the enrollments they may see.
/// </summary>
internal sealed class ListEnrollmentsPolicy : AIToolPermissionPolicy
{
    /// <summary>
    /// Initializes a new instance of the <see cref="ListEnrollmentsPolicy"/> class.
    /// </summary>
    /// <param name="authorizationService">The authorization service.</param>
    public ListEnrollmentsPolicy(IAuthorizationService authorizationService)
        : base(authorizationService)
    {
    }

    /// <inheritdoc/>
    public override Permission Permission => LearningPermissions.ViewEnrollments;

    /// <inheritdoc/>
    public override async Task<bool> CanOfferAsync(ClaimsPrincipal user)
        => await AuthorizationService.AuthorizeAsync(user, Permission) || await AuthorizationService.AuthorizeAsync(user, LearningPermissions.ManageOwnCourses);

    /// <inheritdoc/>
    public override async ValueTask<AIToolAccessDecision> AuthorizeAsync(AIToolAccessContext context, CancellationToken cancellationToken = default)
    {
        ArgumentNullException.ThrowIfNull(context);

        return await CanOfferAsync(context.User) ? AIToolAccessDecision.Allow() : AIToolAccessDecision.Refuse();
    }
}
