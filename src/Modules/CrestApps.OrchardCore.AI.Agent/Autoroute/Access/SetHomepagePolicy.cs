using System.Security.Claims;
using CrestApps.Core.AI.Tooling;
using CrestApps.OrchardCore.AI.Agent.Contents.Access;
using Microsoft.AspNetCore.Authorization;
using OrchardCore.Autoroute;
using OrchardCore.ContentManagement;
using OrchardCore.ContentManagement.Metadata;
using OrchardCore.Contents;
using OrchardCore.Security.Permissions;

namespace CrestApps.OrchardCore.AI.Agent.Autoroute.Access;

/// <summary>
/// Checks what making a content item the home page needs: the permission to set the home page, and the one to publish the
/// item, because setting the home page publishes it.
/// </summary>
internal sealed class SetHomepagePolicy : ContentItemToolPolicy
{
    /// <summary>
    /// Initializes a new instance of the <see cref="SetHomepagePolicy"/> class.
    /// </summary>
    /// <param name="authorizationService">The authorization service.</param>
    /// <param name="contentManager">The content manager.</param>
    /// <param name="contentDefinitionManager">The content definition manager.</param>
    public SetHomepagePolicy(
        IAuthorizationService authorizationService,
        IContentManager contentManager,
        IContentDefinitionManager contentDefinitionManager)
        : base(authorizationService, contentManager, contentDefinitionManager)
    {
    }

    /// <inheritdoc/>
    public override Permission Permission => AutoroutePermissions.SetHomepage;

    /// <inheritdoc/>
    public override Task<bool> CanOfferAsync(ClaimsPrincipal user)
    {
        return AuthorizationService.AuthorizeAsync(user, Permission);
    }

    /// <inheritdoc/>
    protected override async Task<bool> IsAuthorizedAsync(AIToolAccessContext context, ContentItem record)
    {
        return await AuthorizationService.AuthorizeAsync(context.User, Permission) &&
            await AuthorizationService.AuthorizeAsync(context.User, CommonPermissions.PublishContent, record);
    }
}
