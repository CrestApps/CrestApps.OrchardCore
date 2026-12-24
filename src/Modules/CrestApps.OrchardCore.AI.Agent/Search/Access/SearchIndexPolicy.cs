using System.Security.Claims;
using CrestApps.Core.AI.Extensions;
using CrestApps.Core.AI.Tooling;
using CrestApps.OrchardCore.AI.Access;
using Microsoft.AspNetCore.Authorization;
using OrchardCore.Entities;
using OrchardCore.Indexing;
using OrchardCore.Indexing.Core;
using OrchardCore.Indexing.Models;
using OrchardCore.Search.Models;
using OrchardCore.Security.Permissions;
using OrchardCore.Settings;

namespace CrestApps.OrchardCore.AI.Agent.Search.Access;

/// <summary>
/// Checks the permission to search the index a call names, or the default index of the site search. It can be granted
/// for one index.
/// </summary>
internal sealed class SearchIndexPolicy : AIToolRecordPolicy<IndexProfile>
{
    private readonly IIndexProfileManager _indexProfileManager;
    private readonly ISiteService _siteService;

    /// <summary>
    /// Initializes a new instance of the <see cref="SearchIndexPolicy"/> class.
    /// </summary>
    /// <param name="authorizationService">The authorization service.</param>
    /// <param name="indexProfileManager">The index profile manager.</param>
    /// <param name="siteService">The site service.</param>
    public SearchIndexPolicy(
        IAuthorizationService authorizationService,
        IIndexProfileManager indexProfileManager,
        ISiteService siteService)
        : base(authorizationService)
    {
        _indexProfileManager = indexProfileManager;
        _siteService = siteService;
    }

    /// <inheritdoc/>
    public override Permission Permission => IndexingPermissions.QuerySearchIndex;

    /// <inheritdoc/>
    public override async Task<bool> CanOfferAsync(ClaimsPrincipal user)
    {
        if (await AuthorizationService.AuthorizeAsync(user, Permission))
        {
            return true;
        }

        foreach (var indexProfile in await _indexProfileManager.GetAllAsync())
        {
            if (await AuthorizationService.AuthorizeAsync(user, Permission, indexProfile))
            {
                return true;
            }
        }

        return false;
    }

    /// <inheritdoc/>
    protected override async ValueTask<IndexProfile> FindAsync(AIToolAccessContext context, CancellationToken cancellationToken)
    {
        if (context.Arguments.TryGetFirstString("index", out var index))
        {
            return await _indexProfileManager.FindByNameAsync(index.Trim());
        }

        var site = await _siteService.GetSiteSettingsAsync();

        return site.TryGet<SearchSettings>(out var settings) && !string.IsNullOrEmpty(settings.DefaultIndexProfileName)
            ? await _indexProfileManager.FindByNameAsync(settings.DefaultIndexProfileName)
            : null;
    }

    /// <inheritdoc/>
    protected override async Task<bool> CanRunWithoutRecordAsync(AIToolAccessContext context)
    {
        // Without a default index there is nothing to search, and the tool says how to set one.
        return !context.Arguments.TryGetFirstString("index", out _) && await CanOfferAsync(context.User);
    }

    /// <inheritdoc/>
    protected override string GetRefusal(AIToolAccessContext context)
    {
        return context.Arguments.TryGetFirstString("index", out var index)
            ? $"The current user may search no index named '{index}'."
            : "The current user may not search the default index of the site.";
    }
}
