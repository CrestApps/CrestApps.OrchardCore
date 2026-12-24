using System.Security.Claims;
using CrestApps.Core.AI.Tooling;
using CrestApps.OrchardCore.AI.Access;
using CrestApps.OrchardCore.ContentTransfer.Models;
using Microsoft.AspNetCore.Authorization;
using OrchardCore.ContentManagement.Metadata;
using OrchardCore.Security.Permissions;

namespace CrestApps.OrchardCore.ContentTransfer.AI.Access;

/// <summary>
/// Checks that the caller may import every content type the tool lists for import, and export every one it lists for
/// export, because the list is the same for everyone. Both permissions can be granted for one content type.
/// </summary>
internal sealed class ListContentTransferTypesPolicy : AIToolPermissionPolicy
{
    private readonly IContentDefinitionManager _contentDefinitionManager;

    /// <summary>
    /// Initializes a new instance of the <see cref="ListContentTransferTypesPolicy"/> class.
    /// </summary>
    /// <param name="authorizationService">The authorization service.</param>
    /// <param name="contentDefinitionManager">The content definition manager.</param>
    public ListContentTransferTypesPolicy(
        IAuthorizationService authorizationService,
        IContentDefinitionManager contentDefinitionManager)
        : base(authorizationService)
    {
        _contentDefinitionManager = contentDefinitionManager;
    }

    /// <inheritdoc/>
    public override Permission Permission => ContentTransferPermissions.ImportContentFromFile;

    /// <summary>
    /// Determines whether a user may pick the tool: they may do what the list offers, for every content type on it.
    /// </summary>
    /// <param name="user">The user.</param>
    /// <returns><see langword="true"/> when the user may pick the tool.</returns>
    public override async Task<bool> CanOfferAsync(ClaimsPrincipal user)
    {
        var hasTypes = false;

        foreach (var definition in await _contentDefinitionManager.ListTypeDefinitionsAsync())
        {
            var settings = definition.GetSettings<ContentTypeTransferSettings>();

            if ((settings.AllowBulkImport && !await AuthorizationService.AuthorizeAsync(user, ContentTransferPermissions.ImportContentFromFile, (object)definition.Name)) ||
                (settings.AllowBulkExport && !await AuthorizationService.AuthorizeAsync(user, ContentTransferPermissions.ExportContentFromFile, (object)definition.Name)))
            {
                return false;
            }

            hasTypes |= settings.AllowBulkImport || settings.AllowBulkExport;
        }

        // Nothing was checked when no content type can be transferred.
        return hasTypes || await AuthorizationService.AuthorizeAsync(user, Permission);
    }

    /// <inheritdoc/>
    public override async ValueTask<AIToolAccessDecision> AuthorizeAsync(AIToolAccessContext context, CancellationToken cancellationToken = default)
    {
        ArgumentNullException.ThrowIfNull(context);

        return await CanOfferAsync(context.User)
            ? AIToolAccessDecision.Allow()
            : AIToolAccessDecision.Refuse("The current user may not import and export every content type on the list. The Import and Export pages show the ones they may use.");
    }
}
