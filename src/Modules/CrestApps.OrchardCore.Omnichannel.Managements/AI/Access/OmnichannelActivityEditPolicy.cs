using System.Security.Claims;
using CrestApps.Core.AI.Tooling;
using CrestApps.OrchardCore.AI.Access;
using CrestApps.OrchardCore.AI.Core;
using CrestApps.OrchardCore.Omnichannel.Core;
using CrestApps.OrchardCore.Omnichannel.Core.Models;
using CrestApps.OrchardCore.Omnichannel.Core.Services;
using Microsoft.AspNetCore.Authorization;
using OrchardCore.ContentManagement;
using OrchardCore.Contents;
using OrchardCore.Security.Permissions;

namespace CrestApps.OrchardCore.Omnichannel.Managements.AI.Access;

/// <summary>
/// Checks who may create or change activities, as the Create, Log Inbound and Edit pages do: somebody with Edit
/// activity, for a contact they may view, and for each activity they change.
/// </summary>
internal sealed class OmnichannelActivityEditPolicy : AIToolPermissionPolicy
{
    private readonly IOmnichannelActivityManager _activityManager;
    private readonly IContentManager _contentManager;

    /// <summary>
    /// Initializes a new instance of the <see cref="OmnichannelActivityEditPolicy"/> class.
    /// </summary>
    /// <param name="authorizationService">The authorization service.</param>
    /// <param name="activityManager">The activity manager.</param>
    /// <param name="contentManager">The content manager.</param>
    public OmnichannelActivityEditPolicy(
        IAuthorizationService authorizationService,
        IOmnichannelActivityManager activityManager,
        IContentManager contentManager)
        : base(authorizationService)
    {
        _activityManager = activityManager;
        _contentManager = contentManager;
    }

    /// <inheritdoc/>
    public override Permission Permission => OmnichannelConstants.Permissions.EditActivity;

    /// <inheritdoc/>
    public override async ValueTask<AIToolAccessDecision> AuthorizeAsync(AIToolAccessContext context, CancellationToken cancellationToken = default)
    {
        ArgumentNullException.ThrowIfNull(context);

        return context.ToolName == UpdateOmnichannelActivitiesTool.TheName
            ? await AuthorizeActivitiesAsync(context, cancellationToken)
            : await AuthorizeContactAsync(context);
    }

    private async Task<AIToolAccessDecision> AuthorizeContactAsync(AIToolAccessContext context)
    {
        if (!await AuthorizationService.AuthorizeAsync(context.User, Permission))
        {
            return AIToolAccessDecision.Refuse();
        }

        var id = AIModuleTools.ReadString(context.Arguments, "contactId");

        if (id is null)
        {
            return AIToolAccessDecision.Refuse("The contactId argument is required. Find the contact or lead with listCrmRecords or listContentItems.");
        }

        var contact = await _contentManager.GetAsync(id, VersionOptions.Published);

        return contact is not null && contact.Has<OmnichannelContactPart>() && await AuthorizationService.AuthorizeAsync(context.User, CommonPermissions.ViewContent, contact)
            ? AIToolAccessDecision.Allow(contact)
            : AIToolAccessDecision.Refuse($"The current user sees no contact or lead with the ID '{id}'. Find it with listCrmRecords or listContentItems.");
    }

    private async Task<AIToolAccessDecision> AuthorizeActivitiesAsync(AIToolAccessContext context, CancellationToken cancellationToken)
    {
        if (!AIModuleTools.TryReadStrings(context.Arguments, "ids", out var ids) || ids.Count == 0)
        {
            return AIToolAccessDecision.Refuse("The ids argument is required: a list of activity IDs from listOmnichannelActivities.");
        }

        if (ids.Count > UpdateOmnichannelActivitiesTool.MaxActivities)
        {
            return AIToolAccessDecision.Refuse($"Give at most {UpdateOmnichannelActivitiesTool.MaxActivities} activities at a time.");
        }

        var refused = new List<string>();

        foreach (var id in ids)
        {
            if (!await MayEditAsync(context.User, id, cancellationToken))
            {
                refused.Add(id);
            }
        }

        return refused.Count == 0
            ? AIToolAccessDecision.Allow()
            : AIToolAccessDecision.Refuse($"The current user has no activity they may change with the ID {string.Join(", ", refused)}. Nothing was changed. Find the activities with listOmnichannelActivities.");
    }

    private async Task<bool> MayEditAsync(ClaimsPrincipal user, string id, CancellationToken cancellationToken)
        => await _activityManager.FindByIdAsync(id, cancellationToken) is { } activity
            && await AuthorizationService.AuthorizeAsync(user, Permission, activity);
}
