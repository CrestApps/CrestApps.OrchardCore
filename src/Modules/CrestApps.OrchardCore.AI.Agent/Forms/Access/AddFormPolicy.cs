using CrestApps.Core.AI.Extensions;
using CrestApps.Core.AI.Tooling;
using CrestApps.OrchardCore.AI.Agent.Contents.Access;
using Microsoft.AspNetCore.Authorization;
using OrchardCore.ContentManagement;
using OrchardCore.ContentManagement.Metadata;
using OrchardCore.Contents;
using OrchardCore.Security.Permissions;

namespace CrestApps.OrchardCore.AI.Agent.Forms.Access;

/// <summary>
/// Checks what adding a form to a page needs: to edit the page, and publish it when the call does; to manage workflows,
/// because the form starts one that goes live at once; and to edit content types, because one is made for the messages.
/// </summary>
internal sealed class AddFormPolicy : ContentItemToolPolicy
{
    /// <summary>
    /// Initializes a new instance of the <see cref="AddFormPolicy"/> class.
    /// </summary>
    /// <param name="authorizationService">The authorization service.</param>
    /// <param name="contentManager">The content manager.</param>
    /// <param name="contentDefinitionManager">The content definition manager.</param>
    public AddFormPolicy(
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
        if (!await AuthorizationService.AuthorizeAsync(context.User, CommonPermissions.EditContent, record) ||
            !await AuthorizationService.AuthorizeAsync(context.User, OrchardCorePermissions.ManageWorkflows) ||
            !await AuthorizationService.AuthorizeAsync(context.User, OrchardCorePermissions.EditContentTypes))
        {
            return false;
        }

        if (!context.Arguments.GetFirstValueOrDefault("isDraft", true) &&
            !await AuthorizationService.AuthorizeAsync(context.User, CommonPermissions.PublishContent, record))
        {
            return false;
        }

        foreach (var widgetType in AddFormToContentItemTool.WidgetTypes)
        {
            if (!await IsNestedItemAuthorizedAsync(context, CommonPermissions.EditContent, await CreateNewItemAsync(context, widgetType)))
            {
                return false;
            }
        }

        return true;
    }

    /// <inheritdoc/>
    protected override string GetRefusal(AIToolAccessContext context)
        => $"{base.GetRefusal(context)} Adding a form also needs the permissions to manage workflows and to edit content types.";
}
