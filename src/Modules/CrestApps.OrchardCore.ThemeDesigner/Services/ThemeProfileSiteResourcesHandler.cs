using CrestApps.OrchardCore.SiteResources.Models;
using CrestApps.OrchardCore.SiteResources.Services;
using CrestApps.OrchardCore.ThemeDesigner.Models;
using Microsoft.AspNetCore.Http;
using OrchardCore.ResourceManagement;

namespace CrestApps.OrchardCore.ThemeDesigner.Services;

/// <summary>
/// Gives a page the stylesheets and scripts of the profile it is rendered with, in place of the site's own by the same
/// name.
/// </summary>
internal sealed class ThemeProfileSiteResourcesHandler : ISiteResourcesHandler
{
    private readonly IThemeProfileContext _profileContext;
    private readonly IHttpContextAccessor _httpContextAccessor;
    private readonly IResourceManager _resourceManager;

    public ThemeProfileSiteResourcesHandler(
        IThemeProfileContext profileContext,
        IHttpContextAccessor httpContextAccessor,
        IResourceManager resourceManager)
    {
        _profileContext = profileContext;
        _httpContextAccessor = httpContextAccessor;
        _resourceManager = resourceManager;
    }

    public async Task ResolvingAsync(SiteResourcesResolvingContext context, CancellationToken cancellationToken = default)
    {
        if (await _profileContext.GetActiveAsync(cancellationToken) is not { } profile)
        {
            return;
        }

        var pathBase = _httpContextAccessor.HttpContext?.Request.PathBase.Value ?? string.Empty;
        var routePrefix = profile.IsPreview ? ThemeDesignerConstants.PreviewResourcesRoutePrefix : ThemeDesignerConstants.PublishedResourcesRoutePrefix;

        foreach (var item in profile.Content.Items.Where(item => ThemeProfileItemKinds.IsResource(item.Kind)))
        {
            if (context.IsAdmin && profile.LeavesAdminAlone && item is { Hidden: false, Resource: { } added })
            {
                // The site's own one by this name stays. Without one, a template that asks for it by name still works.
                if (!context.Entries.Exists(entry => string.Equals(entry.Resource.Name, item.Name, StringComparison.OrdinalIgnoreCase)))
                {
                    DefineEmpty(added);
                }

                continue;
            }

            context.Entries.RemoveAll(entry => string.Equals(entry.Resource.Name, item.Name, StringComparison.OrdinalIgnoreCase));

            if (item.Hidden || item.Resource is not { } resource)
            {
                continue;
            }

            context.Entries.Add(new SiteResourceEntry(resource, SiteResourceService.GetUrl(pathBase, routePrefix, resource)));

            // The page isn't given a resource that is turned off or kept for the other side or another theme, and only
            // the site's own are then defined empty. A template asking for this one by name would fail.
            if (!resource.IsOfferedTo(context.IsAdmin, context.ThemeId))
            {
                DefineEmpty(resource);
            }
        }
    }

    // Without an address and with empty content, the resource manager writes an empty tag for it.
    private void DefineEmpty(SiteResource resource)
    {
        var definition = resource.Type == SiteResourceType.Script
            ? _resourceManager.InlineManifest.DefineScript(resource.Name)
            : _resourceManager.InlineManifest.DefineStyle(resource.Name);

        definition.SetInnerContent(string.Empty);
    }
}
