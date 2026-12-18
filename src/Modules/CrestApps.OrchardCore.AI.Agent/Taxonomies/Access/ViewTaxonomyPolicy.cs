using CrestApps.Core.AI.Extensions;
using CrestApps.Core.AI.Tooling;
using CrestApps.OrchardCore.AI.Agent.Contents.Access;
using Microsoft.AspNetCore.Authorization;
using OrchardCore.ContentManagement;
using OrchardCore.ContentManagement.Metadata;
using OrchardCore.Contents;
using OrchardCore.Security.Permissions;

namespace CrestApps.OrchardCore.AI.Agent.Taxonomies.Access;

/// <summary>
/// Checks the permission to view on the taxonomy a call names. A call that names none lists
/// all of them, which needs the permission to view all content.
/// </summary>
internal sealed class ViewTaxonomyPolicy : ContentItemToolPolicy
{
    /// <summary>
    /// Initializes a new instance of the <see cref="ViewTaxonomyPolicy"/> class.
    /// </summary>
    /// <param name="authorizationService">The authorization service.</param>
    /// <param name="contentManager">The content manager.</param>
    /// <param name="contentDefinitionManager">The content definition manager.</param>
    public ViewTaxonomyPolicy(
        IAuthorizationService authorizationService,
        IContentManager contentManager,
        IContentDefinitionManager contentDefinitionManager)
        : base(authorizationService, contentManager, contentDefinitionManager)
    {
    }

    /// <inheritdoc/>
    public override Permission Permission => CommonPermissions.ViewContent;

    /// <inheritdoc/>
    protected override async ValueTask<ContentItem> FindAsync(AIToolAccessContext context, CancellationToken cancellationToken)
    {
        return context.Arguments.TryGetFirstString("taxonomy", out var name)
            ? (await ContentItemLookup.FindAsync(context.Services, GetTaxonomyTermsTool.TaxonomyContentType, name)).ContentItem
            : null;
    }

    /// <inheritdoc/>
    protected override async Task<bool> CanRunWithoutRecordAsync(AIToolAccessContext context)
    {
        // Without a taxonomy the tool lists all of them, so viewing some content types is not enough.
        return !context.Arguments.TryGetFirstString("taxonomy", out _) && await AuthorizationService.AuthorizeAsync(context.User, Permission);
    }

    /// <inheritdoc/>
    protected override string GetRefusal(AIToolAccessContext context)
    {
        context.Arguments.TryGetFirstString("taxonomy", out var name);

        return $"The user may see no taxonomy named '{name}', or more than one has that title. Call getTaxonomyTerms without a taxonomy to list the ones they may see, and give the content item ID of one of them.";
    }
}
