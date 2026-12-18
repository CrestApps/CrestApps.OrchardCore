using System.Security.Claims;
using CrestApps.Core.AI.Tooling;
using CrestApps.OrchardCore.AI.Access;
using Microsoft.AspNetCore.Authorization;
using OrchardCore.Security.Permissions;

namespace CrestApps.OrchardCore.ContentTransfer.AI.Access;

/// <summary>
/// Checks the permission of the list a call asks for: the one to list content transfer entries for the Import list, and the
/// one to export for the user's own exports.
/// </summary>
internal sealed class ListContentTransferEntriesPolicy : AIToolPermissionPolicy
{
    /// <summary>
    /// Initializes a new instance of the <see cref="ListContentTransferEntriesPolicy"/> class.
    /// </summary>
    /// <param name="authorizationService">The authorization service.</param>
    public ListContentTransferEntriesPolicy(IAuthorizationService authorizationService)
        : base(authorizationService)
    {
    }

    /// <inheritdoc/>
    public override Permission Permission => ContentTransferPermissions.ListContentTransferEntries;

    /// <summary>
    /// Determines whether a user may pick the tool: they may see one of the two lists.
    /// </summary>
    /// <param name="user">The user.</param>
    /// <returns><see langword="true"/> when the user may pick the tool.</returns>
    public override async Task<bool> CanOfferAsync(ClaimsPrincipal user)
    {
        return await AuthorizationService.AuthorizeAsync(user, Permission) ||
            await AuthorizationService.AuthorizeAsync(user, ContentTransferPermissions.ExportContentFromFile);
    }

    /// <inheritdoc/>
    public override async ValueTask<AIToolAccessDecision> AuthorizeAsync(AIToolAccessContext context, CancellationToken cancellationToken = default)
    {
        ArgumentNullException.ThrowIfNull(context);

        var directionText = ContentTransferAIToolBase.ReadString(context.Arguments, "direction");
        var direction = ContentTransferDirection.Import;

        // The tool lists nothing for a direction it can't read, and says which ones there are.
        if (directionText is not null && (int.TryParse(directionText, out _) || !Enum.TryParse(directionText, ignoreCase: true, out direction)))
        {
            return await CanOfferAsync(context.User)
                ? AIToolAccessDecision.Allow()
                : AIToolAccessDecision.Refuse();
        }

        if (direction == ContentTransferDirection.Import)
        {
            return await AuthorizationService.AuthorizeAsync(context.User, Permission)
                ? AIToolAccessDecision.Allow()
                : AIToolAccessDecision.Refuse("The current user may not list the imports. Direction Export lists their own exports, when they may export.");
        }

        return await AuthorizationService.AuthorizeAsync(context.User, ContentTransferPermissions.ExportContentFromFile)
            ? AIToolAccessDecision.Allow()
            : AIToolAccessDecision.Refuse("The current user may not export content, so there are no exports of theirs to list.");
    }
}
