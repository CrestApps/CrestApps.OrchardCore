using Microsoft.AspNetCore.Authorization;
using OrchardCore.ContentManagement;
using OrchardCore.ContentManagement.Metadata;
using OrchardCore.Contents;
using OrchardCore.Security.Permissions;

namespace CrestApps.OrchardCore.AI.Agent.Contents.Access;

/// <summary>
/// Checks the permission to view on the published version of a content item, as its page on the site does.
/// </summary>
internal sealed class ViewPublishedContentItemPolicy : ContentItemToolPolicy
{
    /// <summary>
    /// Initializes a new instance of the <see cref="ViewPublishedContentItemPolicy"/> class.
    /// </summary>
    /// <param name="authorizationService">The authorization service.</param>
    /// <param name="contentManager">The content manager.</param>
    /// <param name="contentDefinitionManager">The content definition manager.</param>
    public ViewPublishedContentItemPolicy(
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
}
