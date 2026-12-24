using System.Security.Claims;
using CrestApps.Core.AI.Extensions;
using CrestApps.Core.AI.Tooling;
using CrestApps.OrchardCore.AI.Access;
using CrestApps.OrchardCore.AI.Core;
using Microsoft.AspNetCore.Authorization;
using Microsoft.AspNetCore.Identity;
using Microsoft.Extensions.DependencyInjection;
using OrchardCore.Security.Permissions;
using OrchardCore.Users;

namespace CrestApps.OrchardCore.AI.Agent.Memory.Access;

/// <summary>
/// Checks the permission to clear one's own AI memory, or the one to clear the memory of other users when the call
/// names somebody else.
/// </summary>
internal sealed class ClearAIUserMemoryPolicy : AIToolPermissionPolicy
{
    /// <summary>
    /// Initializes a new instance of the <see cref="ClearAIUserMemoryPolicy"/> class.
    /// </summary>
    /// <param name="authorizationService">The authorization service.</param>
    public ClearAIUserMemoryPolicy(IAuthorizationService authorizationService)
        : base(authorizationService)
    {
    }

    /// <inheritdoc/>
    public override Permission Permission => AIPermissions.ClearAIMemory;

    /// <inheritdoc/>
    public override async ValueTask<AIToolAccessDecision> AuthorizeAsync(AIToolAccessContext context, CancellationToken cancellationToken = default)
    {
        ArgumentNullException.ThrowIfNull(context);

        var hasName = context.Arguments.TryGetFirstString("userName", out var userName);
        var hasId = context.Arguments.TryGetFirstString("userId", out var userId);
        var isOwn = !hasName && !hasId;

        if (hasName != hasId && context.Services.GetService<UserManager<IUser>>() is { } userManager)
        {
            var user = hasName
                ? await userManager.FindByNameAsync(userName.Trim())
                : await userManager.FindByIdAsync(userId.Trim());

            isOwn = user is not null && string.Equals(await userManager.GetUserIdAsync(user), context.User.FindFirstValue(ClaimTypes.NameIdentifier), StringComparison.Ordinal);
        }

        return await AuthorizationService.AuthorizeAsync(context.User, isOwn ? Permission : AIPermissions.ClearAIMemoryForOthers)
            ? AIToolAccessDecision.Allow()
            : AIToolAccessDecision.Refuse();
    }
}
