using CrestApps.Core.AI.Extensions;
using CrestApps.Core.AI.Tooling;
using Microsoft.AspNetCore.Authorization;
using OrchardCore.ContentManagement;
using OrchardCore.ContentManagement.Metadata;
using OrchardCore.Contents;
using OrchardCore.Security.Permissions;

namespace CrestApps.OrchardCore.AI.Agent.Contents.Access;

/// <summary>
/// Checks the permission to publish on the version of a content item that is restored.
/// </summary>
internal sealed class RestoreContentItemVersionPolicy : ContentItemToolPolicy
{
    /// <summary>
    /// Initializes a new instance of the <see cref="RestoreContentItemVersionPolicy"/> class.
    /// </summary>
    /// <param name="authorizationService">The authorization service.</param>
    /// <param name="contentManager">The content manager.</param>
    /// <param name="contentDefinitionManager">The content definition manager.</param>
    public RestoreContentItemVersionPolicy(
        IAuthorizationService authorizationService,
        IContentManager contentManager,
        IContentDefinitionManager contentDefinitionManager)
        : base(authorizationService, contentManager, contentDefinitionManager)
    {
    }

    /// <inheritdoc/>
    public override Permission Permission => CommonPermissions.PublishContent;

    /// <inheritdoc/>
    protected override async ValueTask<ContentItem> FindAsync(AIToolAccessContext context, CancellationToken cancellationToken)
    {
        return context.Arguments.TryGetFirstString("contentItemVersionId", out var contentItemVersionId)
            ? await ContentManager.GetVersionAsync(contentItemVersionId)
            : null;
    }

    /// <inheritdoc/>
    protected override string GetRefusal(AIToolAccessContext context)
    {
        return context.Arguments.TryGetFirstString("contentItemVersionId", out var contentItemVersionId)
            ? $"The user has no content item version with the ID '{contentItemVersionId}' that they may restore. Use listContentItemVersions to get the version IDs of a content item."
            : "The contentItemVersionId argument is required.";
    }
}
