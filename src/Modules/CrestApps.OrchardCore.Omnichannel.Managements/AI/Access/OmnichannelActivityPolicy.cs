using System.Security.Claims;
using CrestApps.Core.AI.Tooling;
using CrestApps.OrchardCore.AI.Access;
using CrestApps.OrchardCore.AI.Core;
using CrestApps.OrchardCore.Omnichannel.Core;
using CrestApps.OrchardCore.Omnichannel.Core.Models;
using CrestApps.OrchardCore.Omnichannel.Core.Services;
using Microsoft.AspNetCore.Authorization;
using OrchardCore.ContentManagement;
using OrchardCore.Security.Permissions;

namespace CrestApps.OrchardCore.Omnichannel.Managements.AI.Access;

/// <summary>
/// Checks what the activity pages check: the caller's own activities, those of a contact, or every activity each need
/// their own permission, and completing an activity needs the permission to complete it or to complete one's own.
/// </summary>
internal sealed class OmnichannelActivityPolicy : AIToolPermissionPolicy
{
    private static readonly Permission[] _offeredTo =
    [
        OmnichannelConstants.Permissions.ListActivities,
        OmnichannelConstants.Permissions.ListContactActivities,
        OmnichannelConstants.Permissions.ManageActivities,
        OmnichannelConstants.Permissions.CompleteActivity,
        OmnichannelConstants.Permissions.CompleteOwnActivity,
    ];

    private readonly IOmnichannelActivityManager _activityManager;
    private readonly IContentManager _contentManager;

    /// <summary>
    /// Initializes a new instance of the <see cref="OmnichannelActivityPolicy"/> class.
    /// </summary>
    /// <param name="authorizationService">The authorization service.</param>
    /// <param name="activityManager">The activity manager.</param>
    /// <param name="contentManager">The content manager.</param>
    public OmnichannelActivityPolicy(
        IAuthorizationService authorizationService,
        IOmnichannelActivityManager activityManager,
        IContentManager contentManager)
        : base(authorizationService)
    {
        _activityManager = activityManager;
        _contentManager = contentManager;
    }

    /// <inheritdoc/>
    public override Permission Permission => OmnichannelConstants.Permissions.ListActivities;

    /// <summary>
    /// Determines whether a user may pick the tool: they hold one of the permissions of the activity pages.
    /// </summary>
    /// <param name="user">The user.</param>
    /// <returns><see langword="true"/> when the user may pick the tool.</returns>
    public override async Task<bool> CanOfferAsync(ClaimsPrincipal user)
    {
        foreach (var permission in _offeredTo)
        {
            if (await AuthorizationService.AuthorizeAsync(user, permission))
            {
                return true;
            }
        }

        return false;
    }

    /// <inheritdoc/>
    public override async ValueTask<AIToolAccessDecision> AuthorizeAsync(AIToolAccessContext context, CancellationToken cancellationToken = default)
    {
        ArgumentNullException.ThrowIfNull(context);

        if (context.ToolName == ListOmnichannelActivitiesTool.TheName)
        {
            return await AuthorizeListAsync(context);
        }

        var id = AIModuleTools.ReadString(context.Arguments, "id");

        if (id is null)
        {
            return AIToolAccessDecision.Refuse("The id argument is required.");
        }

        var activity = await _activityManager.FindByIdAsync(id, cancellationToken);

        var isAllowed = activity is not null &&
            (context.ToolName == CompleteOmnichannelActivityTool.TheName
                ? await AuthorizationService.AuthorizeAsync(context.User, OmnichannelConstants.Permissions.CompleteActivity, activity)
                : await MayReadAsync(context.User, activity));

        return isAllowed
            ? AIToolAccessDecision.Allow(activity)
            : AIToolAccessDecision.Refuse($"The current user has no activity with the ID '{id}' that they may do this with. It may have gone back to the queue for another agent. Use listOmnichannelActivities to find the right one.");
    }

    private async Task<AIToolAccessDecision> AuthorizeListAsync(AIToolAccessContext context)
    {
        switch (AIModuleTools.ReadString(context.Arguments, "scope")?.ToLowerInvariant())
        {
            case null or "mine":
                return await AuthorizationService.AuthorizeAsync(context.User, OmnichannelConstants.Permissions.ListActivities)
                    ? AIToolAccessDecision.Allow()
                    : AIToolAccessDecision.Refuse();

            case "contact":
                var contactId = AIModuleTools.ReadString(context.Arguments, "contactContentItemId");

                if (contactId is null)
                {
                    return AIToolAccessDecision.Refuse("The scope contact needs the contactContentItemId argument.");
                }

                var contact = await _contentManager.GetAsync(contactId, VersionOptions.Published);

                return contact is not null && await AuthorizationService.AuthorizeAsync(context.User, OmnichannelConstants.Permissions.ListContactActivities, contact)
                    ? AIToolAccessDecision.Allow(contact)
                    : AIToolAccessDecision.Refuse($"The current user may list the activities of no contact with the ID '{contactId}'.");

            case "all":
                return await AuthorizationService.AuthorizeAsync(context.User, OmnichannelConstants.Permissions.ManageActivities)
                    ? AIToolAccessDecision.Allow()
                    : AIToolAccessDecision.Refuse("The current user may not list every activity. Use the scope mine, or contact for the activities of one contact.");

            default:
                return AIToolAccessDecision.Refuse("The scope argument must be mine, contact or all.");
        }
    }

    // Who manages activities sees every one. Anyone else sees their own, and those of a contact whose activities they may
    // list.
    private async Task<bool> MayReadAsync(ClaimsPrincipal user, OmnichannelActivity activity)
    {
        if (await AuthorizationService.AuthorizeAsync(user, OmnichannelConstants.Permissions.ManageActivities))
        {
            return true;
        }

        if (!await AuthorizationService.AuthorizeAsync(user, OmnichannelConstants.Permissions.ListActivities))
        {
            return false;
        }

        var userId = user.FindFirstValue(ClaimTypes.NameIdentifier);

        if (!string.IsNullOrEmpty(userId) &&
            (string.Equals(activity.AssignedToId, userId, StringComparison.Ordinal) ||
                string.Equals(activity.ReservedById, userId, StringComparison.Ordinal)))
        {
            return true;
        }

        if (string.IsNullOrEmpty(activity.ContactContentItemId))
        {
            return false;
        }

        var contact = await _contentManager.GetAsync(activity.ContactContentItemId, VersionOptions.Latest);

        return contact is not null &&
            await AuthorizationService.AuthorizeAsync(user, OmnichannelConstants.Permissions.ListContactActivities, contact);
    }
}
