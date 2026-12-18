using CrestApps.Core.AI.Extensions;
using CrestApps.Core.AI.Tooling;
using Microsoft.AspNetCore.Authorization;
using OrchardCore.ContentManagement;
using OrchardCore.ContentManagement.Metadata;
using OrchardCore.Contents;
using OrchardCore.Security.Permissions;

namespace CrestApps.OrchardCore.AI.Agent.Contents.Access;

/// <summary>
/// Checks the permission to publish on the draft of a content item, as the Publish action of the Content Items page does.
/// </summary>
internal sealed class PublishContentItemDraftPolicy : ContentItemToolPolicy
{
    /// <summary>
    /// Initializes a new instance of the <see cref="PublishContentItemDraftPolicy"/> class.
    /// </summary>
    /// <param name="authorizationService">The authorization service.</param>
    /// <param name="contentManager">The content manager.</param>
    /// <param name="contentDefinitionManager">The content definition manager.</param>
    public PublishContentItemDraftPolicy(
        IAuthorizationService authorizationService,
        IContentManager contentManager,
        IContentDefinitionManager contentDefinitionManager)
        : base(authorizationService, contentManager, contentDefinitionManager)
    {
    }

    /// <inheritdoc/>
    public override Permission Permission => CommonPermissions.PublishContent;

    /// <inheritdoc/>
    protected override VersionOptions Version => VersionOptions.Draft;

    /// <inheritdoc/>
    protected override string GetRefusal(AIToolAccessContext context)
    {
        return context.Arguments.TryGetFirstString("contentItemId", out var contentItemId)
            ? $"The user has no content item with the ID '{contentItemId}' that has a draft they may publish. Use listContentItems to find the right one."
            : "The contentItemId argument is required.";
    }
}
