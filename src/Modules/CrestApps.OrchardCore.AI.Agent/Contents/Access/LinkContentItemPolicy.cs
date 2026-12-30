using CrestApps.Core.AI.Tooling;
using Microsoft.AspNetCore.Authorization;
using OrchardCore.ContentManagement;
using OrchardCore.ContentManagement.Metadata;
using OrchardCore.Contents;
using OrchardCore.Security.Permissions;

namespace CrestApps.OrchardCore.AI.Agent.Contents.Access;

/// <summary>
/// Checks the permission to view on the published content item a link is asked for, whose address the link gives away. A
/// link to an item that is not published holds only the ID the caller gave, so it needs the permission to view content.
/// </summary>
internal sealed class LinkContentItemPolicy : ContentItemToolPolicy
{
    /// <summary>
    /// Initializes a new instance of the <see cref="LinkContentItemPolicy"/> class.
    /// </summary>
    /// <param name="authorizationService">The authorization service.</param>
    /// <param name="contentManager">The content manager.</param>
    /// <param name="contentDefinitionManager">The content definition manager.</param>
    public LinkContentItemPolicy(
        IAuthorizationService authorizationService,
        IContentManager contentManager,
        IContentDefinitionManager contentDefinitionManager)
        : base(authorizationService, contentManager, contentDefinitionManager)
    {
    }

    /// <inheritdoc/>
    public override Permission Permission => CommonPermissions.ViewContent;

    /// <inheritdoc/>
    protected override VersionOptions Version => VersionOptions.Published;

    /// <inheritdoc/>
    protected override Task<bool> CanRunWithoutRecordAsync(AIToolAccessContext context)
        => AuthorizationService.AuthorizeAsync(context.User, Permission);
}
