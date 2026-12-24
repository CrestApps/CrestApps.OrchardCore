using System.Security.Claims;
using CrestApps.Core.AI.Tooling;
using CrestApps.OrchardCore.AI.Access;
using CrestApps.OrchardCore.AI.Core;
using CrestApps.OrchardCore.Omnichannel.Core;
using CrestApps.OrchardCore.Omnichannel.Core.Models;
using Microsoft.AspNetCore.Authorization;
using OrchardCore.ContentManagement;
using OrchardCore.Contents;
using OrchardCore.Security.Permissions;

namespace CrestApps.OrchardCore.Omnichannel.Managements.AI.Access;

/// <summary>
/// Checks who may read or record a person's opt-out: somebody who works activities and, when the call names a contact,
/// who may view that contact, or edit it to record the opt-out on it.
/// </summary>
internal sealed class ContactConsentPolicy : AIToolRecordPolicy<ContentItem>
{
    private readonly IContentManager _contentManager;

    /// <summary>
    /// Initializes a new instance of the <see cref="ContactConsentPolicy"/> class.
    /// </summary>
    /// <param name="authorizationService">The authorization service.</param>
    /// <param name="contentManager">The content manager.</param>
    public ContactConsentPolicy(
        IAuthorizationService authorizationService,
        IContentManager contentManager)
        : base(authorizationService)
    {
        _contentManager = contentManager;
    }

    /// <inheritdoc/>
    public override Permission Permission => OmnichannelConstants.Permissions.EditActivity;

    /// <inheritdoc/>
    public override async Task<bool> CanOfferAsync(ClaimsPrincipal user)
    {
        return await AuthorizationService.AuthorizeAsync(user, Permission) ||
            await AuthorizationService.AuthorizeAsync(user, OmnichannelConstants.Permissions.ListActivities);
    }

    /// <inheritdoc/>
    protected override async ValueTask<ContentItem> FindAsync(AIToolAccessContext context, CancellationToken cancellationToken)
    {
        return AIModuleTools.ReadString(context.Arguments, "contactId") is { } contactId &&
            await _contentManager.GetAsync(contactId, VersionOptions.Latest) is { } contact &&
            contact.Has<OmnichannelContactPart>()
                ? contact
                : null;
    }

    /// <inheritdoc/>
    protected override async Task<bool> IsAuthorizedAsync(AIToolAccessContext context, ContentItem record)
    {
        return await WorksActivitiesAsync(context) &&
            await AuthorizationService.AuthorizeAsync(context.User, Records(context) ? CommonPermissions.EditContent : CommonPermissions.ViewContent, record);
    }

    /// <inheritdoc/>
    protected override async Task<bool> CanRunWithoutRecordAsync(AIToolAccessContext context)
    {
        return AIModuleTools.ReadString(context.Arguments, "contactId") is null && await WorksActivitiesAsync(context);
    }

    /// <inheritdoc/>
    protected override string GetRefusal(AIToolAccessContext context)
    {
        return AIModuleTools.ReadString(context.Arguments, "contactId") is { } contactId
            ? $"The current user may not do this for a contact with the ID '{contactId}'. Leave contactId out to use the number or address alone."
            : null;
    }

    private static bool Records(AIToolAccessContext context)
    {
        return context.ToolName != CheckContactConsentTool.TheName;
    }

    private Task<bool> WorksActivitiesAsync(AIToolAccessContext context)
    {
        return Records(context)
            ? AuthorizationService.AuthorizeAsync(context.User, Permission)
            : CanOfferAsync(context.User);
    }
}
