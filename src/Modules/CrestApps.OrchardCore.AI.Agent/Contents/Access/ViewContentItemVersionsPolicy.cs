using CrestApps.Core.AI.Tooling;
using Microsoft.AspNetCore.Authorization;
using OrchardCore.ContentManagement;
using OrchardCore.ContentManagement.Metadata;
using OrchardCore.Contents;
using OrchardCore.Security.Permissions;

namespace CrestApps.OrchardCore.AI.Agent.Contents.Access;

/// <summary>
/// Checks the permission to view on a content item whose versions are listed. Someone who may not preview or edit the item
/// sees only its published version: the drafts and the earlier versions name titles the site does not show.
/// </summary>
internal sealed class ViewContentItemVersionsPolicy : ContentItemVersionsPolicy
{
    /// <summary>
    /// Initializes a new instance of the <see cref="ViewContentItemVersionsPolicy"/> class.
    /// </summary>
    /// <param name="authorizationService">The authorization service.</param>
    /// <param name="contentManager">The content manager.</param>
    /// <param name="contentDefinitionManager">The content definition manager.</param>
    public ViewContentItemVersionsPolicy(
        IAuthorizationService authorizationService,
        IContentManager contentManager,
        IContentDefinitionManager contentDefinitionManager)
        : base(authorizationService, contentManager, contentDefinitionManager)
    {
    }

    /// <inheritdoc/>
    public override Permission Permission => CommonPermissions.ViewContent;

    /// <inheritdoc/>
    protected override async ValueTask<ContentItemVersions> FindAsync(AIToolAccessContext context, CancellationToken cancellationToken)
    {
        var versions = await base.FindAsync(context, cancellationToken);

        if (versions is null || await ContentItemDrafts.MaySeeAsync(AuthorizationService, context.User, versions.Current))
        {
            return versions;
        }

        var published = versions.All.Where(version => version.Published).ToList();

        return published.Count == 0
            ? null
            : new ContentItemVersions(published[0], published);
    }
}
