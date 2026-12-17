using CrestApps.Core.AI.Extensions;
using CrestApps.Core.AI.Tooling;
using Microsoft.AspNetCore.Authorization;
using OrchardCore.ContentManagement;
using OrchardCore.ContentManagement.Metadata;
using OrchardCore.Contents;
using OrchardCore.Security.Permissions;

namespace CrestApps.OrchardCore.AI.Agent.Contents.Access;

/// <summary>
/// Checks what changing an item nested in a content item needs on that content item: the permission to edit, and the one to
/// publish unless the change is saved as a draft. The permissions of the nested item's own content type are not
/// checked.
/// </summary>
internal sealed class EditNestedContentItemPolicy : ContentItemToolPolicy
{
    /// <summary>
    /// Initializes a new instance of the <see cref="EditNestedContentItemPolicy"/> class.
    /// </summary>
    /// <param name="authorizationService">The authorization service.</param>
    /// <param name="contentManager">The content manager.</param>
    /// <param name="contentDefinitionManager">The content definition manager.</param>
    public EditNestedContentItemPolicy(
        IAuthorizationService authorizationService,
        IContentManager contentManager,
        IContentDefinitionManager contentDefinitionManager)
        : base(authorizationService, contentManager, contentDefinitionManager)
    {
    }

    /// <inheritdoc/>
    public override Permission Permission => CommonPermissions.EditContent;

    /// <inheritdoc/>
    protected override async Task<bool> IsAuthorizedAsync(AIToolAccessContext context, ContentItem record)
    {
        return await AuthorizationService.AuthorizeAsync(context.User, CommonPermissions.EditContent, record) &&
            (context.Arguments.GetFirstValueOrDefault("isDraft", true) || await AuthorizationService.AuthorizeAsync(context.User, CommonPermissions.PublishContent, record));
    }
}
