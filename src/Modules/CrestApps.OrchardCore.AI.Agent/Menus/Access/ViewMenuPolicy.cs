using CrestApps.Core.AI.Extensions;
using CrestApps.Core.AI.Tooling;
using CrestApps.OrchardCore.AI.Agent.Contents.Access;
using Microsoft.AspNetCore.Authorization;
using OrchardCore.ContentManagement;
using OrchardCore.ContentManagement.Metadata;
using OrchardCore.Security.Permissions;

namespace CrestApps.OrchardCore.AI.Agent.Menus.Access;

/// <summary>
/// Checks the permission to view on the menu a call names, and picks the version the caller may see. A call that names none
/// lists all of them, which needs the permission to view all content.
/// </summary>
internal sealed class ViewMenuPolicy : ViewNamedContentItemPolicy
{
    /// <summary>
    /// Initializes a new instance of the <see cref="ViewMenuPolicy"/> class.
    /// </summary>
    /// <param name="authorizationService">The authorization service.</param>
    /// <param name="contentManager">The content manager.</param>
    /// <param name="contentDefinitionManager">The content definition manager.</param>
    public ViewMenuPolicy(
        IAuthorizationService authorizationService,
        IContentManager contentManager,
        IContentDefinitionManager contentDefinitionManager)
        : base(authorizationService, contentManager, contentDefinitionManager)
    {
    }

    /// <inheritdoc/>
    protected override string ContentType => GetMenuTreeTool.MenuContentType;

    /// <inheritdoc/>
    protected override string ArgumentName => "menu";

    /// <inheritdoc/>
    protected override Permission EditorPermission => OrchardCorePermissions.ManageMenu;

    /// <inheritdoc/>
    protected override string GetRefusal(AIToolAccessContext context)
    {
        context.Arguments.TryGetFirstString(ArgumentName, out var name);

        return $"The user may see no menu named '{name}', or more than one has that title. Call getMenuTree without a menu to list the ones they may see, and give the content item ID of one of them.";
    }
}
