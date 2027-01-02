using System.Security.Claims;
using CrestApps.Core.AI.Tooling;
using CrestApps.OrchardCore.AI.Access;
using CrestApps.OrchardCore.AI.Core;
using CrestApps.OrchardCore.Learning.Core.Services;
using CrestApps.OrchardCore.Staff.Core.Services;
using Microsoft.AspNetCore.Authorization;
using OrchardCore.Security.Permissions;

namespace CrestApps.OrchardCore.Learning.AI.Access;

/// <summary>
/// Lets a learner see their own record, as 'My learning' does, and someone who may view learner records see everyone's.
/// </summary>
internal sealed class LearnerRecordPolicy : AIToolPermissionPolicy
{
    private readonly PersonLookup _users;

    /// <summary>
    /// Initializes a new instance of the <see cref="LearnerRecordPolicy"/> class.
    /// </summary>
    /// <param name="authorizationService">The authorization service.</param>
    /// <param name="users">Finds the person a call names.</param>
    public LearnerRecordPolicy(
        IAuthorizationService authorizationService,
        PersonLookup users)
        : base(authorizationService)
    {
        _users = users;
    }

    /// <inheritdoc/>
    public override Permission Permission => LearningPermissions.ViewLearnerRecords;

    /// <inheritdoc/>
    public override async Task<bool> CanOfferAsync(ClaimsPrincipal user)
        => await AuthorizationService.AuthorizeAsync(user, Permission) || await AuthorizationService.AuthorizeAsync(user, LearningPermissions.AccessLearning);

    /// <inheritdoc/>
    public override async ValueTask<AIToolAccessDecision> AuthorizeAsync(AIToolAccessContext context, CancellationToken cancellationToken = default)
    {
        ArgumentNullException.ThrowIfNull(context);

        if (await AuthorizationService.AuthorizeAsync(context.User, Permission))
        {
            return AIToolAccessDecision.Allow();
        }

        var userId = context.User?.FindFirstValue(ClaimTypes.NameIdentifier);
        var reference = AIModuleTools.ReadString(context.Arguments, "person");

        // The same words whether the person exists or not, so nobody learns who has an account.
        return !string.IsNullOrEmpty(userId)
            && await AuthorizationService.AuthorizeAsync(context.User, LearningPermissions.AccessLearning)
            && (PersonLookup.IsCaller(reference) || (await _users.FindPersonAsync(reference, context.User, cancellationToken)).Person?.UserId == userId)
            ? AIToolAccessDecision.Allow()
            : AIToolAccessDecision.Refuse("The current user may see only their own learner record. Course staff see the enrollments of their courses with listEnrollments.");
    }
}
