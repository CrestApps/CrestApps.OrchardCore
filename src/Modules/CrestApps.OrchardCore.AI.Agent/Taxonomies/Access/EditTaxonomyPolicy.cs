using CrestApps.Core.AI.Extensions;
using CrestApps.Core.AI.Tooling;
using CrestApps.OrchardCore.AI.Access;
using Microsoft.AspNetCore.Authorization;
using OrchardCore.ContentManagement;
using OrchardCore.Contents;
using OrchardCore.Security.Permissions;

namespace CrestApps.OrchardCore.AI.Agent.Taxonomies.Access;

/// <summary>
/// Checks what changing the items of a taxonomy needs: the permission of its editor, and the one to publish the taxonomy when the
/// change is published.
/// </summary>
internal sealed class EditTaxonomyPolicy : AIToolRecordPolicy<ContentItem>
{
    private readonly IContentManager _contentManager;

    /// <summary>
    /// Initializes a new instance of the <see cref="EditTaxonomyPolicy"/> class.
    /// </summary>
    /// <param name="authorizationService">The authorization service.</param>
    /// <param name="contentManager">The content manager.</param>
    public EditTaxonomyPolicy(
        IAuthorizationService authorizationService,
        IContentManager contentManager)
        : base(authorizationService)
    {
        _contentManager = contentManager;
    }

    /// <inheritdoc/>
    public override Permission Permission => OrchardCorePermissions.ManageTaxonomies;

    /// <inheritdoc/>
    protected override async ValueTask<ContentItem> FindAsync(AIToolAccessContext context, CancellationToken cancellationToken)
    {
        return context.Arguments.TryGetFirstString("taxonomyContentItemId", out var contentItemId)
            ? await _contentManager.GetAsync(contentItemId, VersionOptions.Latest)
            : null;
    }

    /// <inheritdoc/>
    protected override async Task<bool> IsAuthorizedAsync(AIToolAccessContext context, ContentItem record)
    {
        return await AuthorizationService.AuthorizeAsync(context.User, Permission) &&
            (!context.Arguments.GetFirstValueOrDefault("publish", false) || await AuthorizationService.AuthorizeAsync(context.User, CommonPermissions.PublishContent, record));
    }

    /// <inheritdoc/>
    protected override string GetRefusal(AIToolAccessContext context)
    {
        return context.Arguments.TryGetFirstString("taxonomyContentItemId", out var contentItemId)
            ? $"The user has no taxonomy with the content item ID '{contentItemId}' that they may change. Publishing the change needs the permission to publish too. Use getTaxonomyTerms to find the right one."
            : "The taxonomyContentItemId argument is required.";
    }
}
