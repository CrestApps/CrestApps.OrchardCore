using System.Security.Claims;
using CrestApps.Core.AI.Extensions;
using CrestApps.Core.AI.Tooling;
using CrestApps.OrchardCore.AI.Access;
using Microsoft.AspNetCore.Authorization;
using OrchardCore.ContentManagement;
using OrchardCore.ContentManagement.Metadata;
using OrchardCore.ContentManagement.Metadata.Models;
using OrchardCore.Contents;
using OrchardCore.Security.Permissions;

namespace CrestApps.OrchardCore.AI.Agent.Contents.Access;

/// <summary>
/// Checks whether the caller may see how items of the content types a call names are built: the permission to view
/// content types, or the one to edit items of those types. An editor needs it to create or change an item.
/// </summary>
internal sealed class EditContentTypeItemsPolicy : AIToolPermissionPolicy
{
    private readonly IContentManager _contentManager;
    private readonly IContentDefinitionManager _contentDefinitionManager;

    /// <summary>
    /// Initializes a new instance of the <see cref="EditContentTypeItemsPolicy"/> class.
    /// </summary>
    /// <param name="authorizationService">The authorization service.</param>
    /// <param name="contentManager">The content manager.</param>
    /// <param name="contentDefinitionManager">The content definition manager.</param>
    public EditContentTypeItemsPolicy(
        IAuthorizationService authorizationService,
        IContentManager contentManager,
        IContentDefinitionManager contentDefinitionManager)
        : base(authorizationService)
    {
        _contentManager = contentManager;
        _contentDefinitionManager = contentDefinitionManager;
    }

    /// <inheritdoc/>
    public override Permission Permission => OrchardCorePermissions.ViewContentTypes;

    /// <inheritdoc/>
    public override async Task<bool> CanOfferAsync(ClaimsPrincipal user)
    {
        return await AuthorizationService.AuthorizeAsync(user, Permission) ||
            await AuthorizationService.AuthorizeContentTypeDefinitionsAsync(user, CommonPermissions.EditContent, await _contentDefinitionManager.ListTypeDefinitionsAsync(), _contentManager);
    }

    /// <inheritdoc/>
    public override async ValueTask<AIToolAccessDecision> AuthorizeAsync(AIToolAccessContext context, CancellationToken cancellationToken = default)
    {
        ArgumentNullException.ThrowIfNull(context);

        if (await AuthorizationService.AuthorizeAsync(context.User, Permission))
        {
            return AIToolAccessDecision.Allow();
        }

        if (!await CanOfferAsync(context.User))
        {
            return AIToolAccessDecision.Refuse();
        }

        foreach (var name in GetNames(context))
        {
            // The tool reports a type that does not exist. A type that is not securable, such as a widget, has no
            // permission of its own.
            if (await _contentDefinitionManager.GetTypeDefinitionAsync(name) is { } definition &&
                definition.IsSecurable() &&
                !await AuthorizationService.AuthorizeContentTypeAsync(context.User, CommonPermissions.EditContent, definition, context.User.FindFirstValue(ClaimTypes.NameIdentifier)))
            {
                return AIToolAccessDecision.Refuse($"The current user may not edit items of the content type '{name}'.");
            }
        }

        return AIToolAccessDecision.Allow();
    }

    // The names the tool reads, the way it reads them.
    private static string[] GetNames(AIToolAccessContext context)
    {
        if (context.ToolName == GetContentItemSchemaTool.TheName)
        {
            return GetContentItemSchemaTool.GetRequestedContentTypes(context.Arguments);
        }

        return context.Arguments.TryGetFirstString("contentType", out var name)
            ? [name]
            : [];
    }
}
