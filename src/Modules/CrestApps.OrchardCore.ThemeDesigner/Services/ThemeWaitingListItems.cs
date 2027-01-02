using Microsoft.AspNetCore.Authorization;
using Microsoft.AspNetCore.Http;
using OrchardCore.Admin;
using OrchardCore.ContentManagement;
using OrchardCore.Contents;

namespace CrestApps.OrchardCore.ThemeDesigner.Services;

/// <summary>
/// Shows a designer a list with the drafts of its items, so a page that lists them is judged before any of them is
/// published. Visitors, staff who preview nothing, and the admin's own lists get what Orchard Core gives them.
/// </summary>
internal sealed class ThemeWaitingListItems
{
    private readonly IHttpContextAccessor _httpContextAccessor;
    private readonly IAuthorizationService _authorizationService;
    private readonly IContentManager _contentManager;
    private readonly ThemePrivateRendering _rendering;

    public ThemeWaitingListItems(
        IHttpContextAccessor httpContextAccessor,
        IAuthorizationService authorizationService,
        IContentManager contentManager,
        ThemePrivateRendering rendering)
    {
        _httpContextAccessor = httpContextAccessor;
        _authorizationService = authorizationService;
        _contentManager = contentManager;
        _rendering = rendering;
    }

    /// <summary>
    /// Gets whether the lists of this page show drafts.
    /// </summary>
    public async ValueTask<bool> AreShownAsync()
        => _httpContextAccessor.HttpContext is { User: not null } httpContext &&
            !AdminAttribute.IsApplied(httpContext) &&
            await _rendering.IsPrivateAsync();

    /// <summary>
    /// Takes out the drafts the designer may not see, and puts the published version of each back when it has one.
    /// </summary>
    /// <param name="contentItems">The latest versions of the items of a list.</param>
    public async Task<IReadOnlyList<ContentItem>> FilterAsync(IEnumerable<ContentItem> contentItems)
    {
        var user = _httpContextAccessor.HttpContext?.User;
        var shown = new List<ContentItem>();

        foreach (var contentItem in contentItems)
        {
            if (contentItem.Published || (user is not null && await _authorizationService.AuthorizeAsync(user, CommonPermissions.PreviewContent, contentItem)))
            {
                shown.Add(contentItem);
            }
            else if (await _contentManager.GetAsync(contentItem.ContentItemId) is { } published)
            {
                shown.Add(published);
            }
        }

        return shown;
    }
}
