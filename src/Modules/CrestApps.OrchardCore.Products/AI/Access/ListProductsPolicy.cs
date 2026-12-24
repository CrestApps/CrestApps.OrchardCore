using System.Security.Claims;
using CrestApps.Core.AI.Tooling;
using CrestApps.OrchardCore.AI.Access;
using CrestApps.OrchardCore.Products.Services;
using Microsoft.AspNetCore.Authorization;
using OrchardCore.ContentManagement;
using OrchardCore.ContentManagement.Metadata;
using OrchardCore.Contents;
using OrchardCore.Security.Permissions;

namespace CrestApps.OrchardCore.Products.AI.Access;

/// <summary>
/// Checks what the list of products needs: the permission to list content, and the permission to view the products of
/// each product type the call lists: the one it names, or every one.
/// </summary>
internal sealed class ListProductsPolicy : AIToolPermissionPolicy
{
    private readonly IContentDefinitionManager _contentDefinitionManager;
    private readonly ProductContentTypes _productTypes;

    /// <summary>
    /// Initializes a new instance of the <see cref="ListProductsPolicy"/> class.
    /// </summary>
    /// <param name="authorizationService">The authorization service.</param>
    /// <param name="contentDefinitionManager">The content definition manager.</param>
    /// <param name="productTypes">The content types whose items are products.</param>
    public ListProductsPolicy(
        IAuthorizationService authorizationService,
        IContentDefinitionManager contentDefinitionManager,
        ProductContentTypes productTypes)
        : base(authorizationService)
    {
        _contentDefinitionManager = contentDefinitionManager;
        _productTypes = productTypes;
    }

    /// <inheritdoc/>
    public override Permission Permission => CommonPermissions.ListContent;

    /// <inheritdoc/>
    public override async Task<bool> CanOfferAsync(ClaimsPrincipal user)
    {
        return await AuthorizationService.AuthorizeAsync(user, Permission) &&
            (await GetViewableTypesAsync(user, await _productTypes.GetProductTypesAsync(_contentDefinitionManager))).Count > 0;
    }

    /// <inheritdoc/>
    public override async ValueTask<AIToolAccessDecision> AuthorizeAsync(AIToolAccessContext context, CancellationToken cancellationToken = default)
    {
        ArgumentNullException.ThrowIfNull(context);

        if (!await AuthorizationService.AuthorizeAsync(context.User, Permission))
        {
            return AIToolAccessDecision.Refuse();
        }

        // The tool lists the product type the call names, matched as it is written, or every product type. It lists
        // nothing for a name that is no product type.
        var types = await _productTypes.GetProductTypesAsync(_contentDefinitionManager);
        var contentType = ProductsAIToolBase.ReadString(context.Arguments, "contentType");
        var listed = contentType is null
            ? types
            : types.Where(type => string.Equals(type, contentType, StringComparison.Ordinal)).ToList();
        var viewable = await GetViewableTypesAsync(context.User, types);

        return listed.All(viewable.Contains)
            ? AIToolAccessDecision.Allow()
            : AIToolAccessDecision.Refuse($"The current user may not view the products of every product type this call lists. Name one they may view in contentType: {string.Join(", ", viewable)}.");
    }

    private async Task<List<string>> GetViewableTypesAsync(ClaimsPrincipal user, IEnumerable<string> types)
    {
        var viewable = new List<string>();

        foreach (var type in types)
        {
            if (await AuthorizationService.AuthorizeAsync(user, CommonPermissions.ViewContent, new ContentItem { ContentType = type }))
            {
                viewable.Add(type);
            }
        }

        return viewable;
    }
}
