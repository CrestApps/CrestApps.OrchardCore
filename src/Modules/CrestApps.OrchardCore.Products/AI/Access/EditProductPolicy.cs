using System.Security.Claims;
using CrestApps.Core.AI.Tooling;
using CrestApps.OrchardCore.AI.Access;
using CrestApps.OrchardCore.Products.Core.Models;
using Microsoft.AspNetCore.Authorization;
using OrchardCore.ContentManagement;
using OrchardCore.ContentManagement.Metadata;
using OrchardCore.ContentManagement.Metadata.Models;
using OrchardCore.Contents;
using OrchardCore.Security.Permissions;

namespace CrestApps.OrchardCore.Products.AI.Access;

/// <summary>
/// Checks what changing a product needs, as its editor does: the permission to edit the product, and the one to publish
/// it when the call publishes the change. Both can be granted for one content type or for the caller's own products.
/// </summary>
internal sealed class EditProductPolicy : AIToolRecordPolicy<ContentItem>
{
    private readonly IContentManager _contentManager;
    private readonly IContentDefinitionManager _contentDefinitionManager;

    /// <summary>
    /// Initializes a new instance of the <see cref="EditProductPolicy"/> class.
    /// </summary>
    /// <param name="authorizationService">The authorization service.</param>
    /// <param name="contentManager">The content manager.</param>
    /// <param name="contentDefinitionManager">The content definition manager.</param>
    public EditProductPolicy(
        IAuthorizationService authorizationService,
        IContentManager contentManager,
        IContentDefinitionManager contentDefinitionManager)
        : base(authorizationService)
    {
        _contentManager = contentManager;
        _contentDefinitionManager = contentDefinitionManager;
    }

    /// <inheritdoc/>
    public override Permission Permission => CommonPermissions.EditContent;

    /// <summary>
    /// Determines whether a user may pick the tool: they may edit products of at least one type, or their own.
    /// </summary>
    /// <param name="user">The user.</param>
    /// <returns><see langword="true"/> when the user may pick the tool.</returns>
    public override async Task<bool> CanOfferAsync(ClaimsPrincipal user)
    {
        var productTypes = (await _contentDefinitionManager.ListTypeDefinitionsAsync()).Where(IsProductType);

        return await AuthorizationService.AuthorizeContentTypeDefinitionsAsync(user, Permission, productTypes, _contentManager);
    }

    /// <inheritdoc/>
    protected override async ValueTask<ContentItem> FindAsync(AIToolAccessContext context, CancellationToken cancellationToken)
    {
        if (ProductsAIToolBase.ReadString(context.Arguments, "contentItemId") is not { } contentItemId ||
            await _contentManager.GetAsync(contentItemId, VersionOptions.Latest) is not { } product)
        {
            return null;
        }

        return IsProductType(await _contentDefinitionManager.GetTypeDefinitionAsync(product.ContentType))
            ? product
            : null;
    }

    /// <inheritdoc/>
    protected override async Task<bool> IsAuthorizedAsync(AIToolAccessContext context, ContentItem record)
    {
        if (!await AuthorizationService.AuthorizeAsync(context.User, Permission, record))
        {
            return false;
        }

        if (!IsPublishing(context))
        {
            return true;
        }

        // The tool keeps the change of a product that was never published in its draft, whatever the call asks.
        var hasPublishedVersion = record.Published ||
            await _contentManager.GetAsync(record.ContentItemId, VersionOptions.Published) is not null;

        return !hasPublishedVersion || await AuthorizationService.AuthorizeAsync(context.User, CommonPermissions.PublishContent, record);
    }

    /// <inheritdoc/>
    protected override string GetRefusal(AIToolAccessContext context)
    {
        if (ProductsAIToolBase.ReadString(context.Arguments, "contentItemId") is not { } contentItemId)
        {
            return "The contentItemId argument is required. Use listProducts to find it.";
        }

        return IsPublishing(context)
            ? $"The current user may not change and publish a product with the content item ID '{contentItemId}'. Leave publish out to save the change in a draft, or use listProducts to find the right product."
            : $"The current user may not change a product with the content item ID '{contentItemId}'. Use listProducts to find the right one.";
    }

    private static bool IsPublishing(AIToolAccessContext context)
    {
        return ProductsAIToolBase.ReadBool(context.Arguments, "publish") == true;
    }

    private static bool IsProductType(ContentTypeDefinition definition)
    {
        return definition is not null && definition.Parts.Any(part => part.PartDefinition?.Name == nameof(ProductPart));
    }
}
