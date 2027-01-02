using CrestApps.OrchardCore.Models;
using CrestApps.OrchardCore.SiteResources.Models;
using CrestApps.OrchardCore.SiteResources.Services;
using Microsoft.AspNetCore.Mvc;
using Microsoft.AspNetCore.Mvc.Filters;
using Microsoft.AspNetCore.Mvc.RazorPages;
using OrchardCore.Admin;
using OrchardCore.DisplayManagement.Theming;
using OrchardCore.Documents;
using OrchardCore.ResourceManagement;

namespace CrestApps.OrchardCore.SiteResources.Filters;

/// <summary>
/// Defines the site resources offered to the page (its side and its theme) in the request's resource manifest, so
/// templates can ask for the on-demand ones by name, and adds the global ones to the page. A stored resource the page is
/// not offered is defined with nothing in it, so a template that still asks for it gets nothing instead of failing.
/// </summary>
internal sealed class SiteResourcesFilter : IAsyncResultFilter
{
    private readonly ISiteResourceService _siteResourceService;
    private readonly IDocumentManager<DictionaryDocument<SiteResource>> _documentManager;
    private readonly IResourceManager _resourceManager;
    private readonly IThemeManager _themeManager;

    public SiteResourcesFilter(
        ISiteResourceService siteResourceService,
        IDocumentManager<DictionaryDocument<SiteResource>> documentManager,
        IResourceManager resourceManager,
        IThemeManager themeManager)
    {
        _siteResourceService = siteResourceService;
        _documentManager = documentManager;
        _resourceManager = resourceManager;
        _themeManager = themeManager;
    }

    public async Task OnResultExecutionAsync(ResultExecutingContext context, ResultExecutionDelegate next)
    {
        // Only full pages render the layout that outputs the resources.
        if (context.Result is ViewResult or PageResult)
        {
            // The theme the page is rendered with: the admin theme on admin pages, the site's theme elsewhere.
            var theme = await _themeManager.GetThemeAsync();
            var entries = await _siteResourceService.GetPageResourcesAsync(AdminAttribute.IsApplied(context.HttpContext), theme?.Id, context.HttpContext.RequestAborted);

            foreach (var entry in entries)
            {
                Define(entry);
            }

            // A template may still ask by name for a resource that is turned off, or that is kept for the other side of
            // the site or for another theme. The resource manager fails the whole page for a name nobody defines.
            var document = await _documentManager.GetOrCreateImmutableAsync();

            foreach (var resource in SiteResourceService.GetWithheld(document.Records.Values, entries))
            {
                DefineEmpty(resource);
            }

            foreach (var entry in entries.Where(entry => entry.Resource.Placement == SiteResourcePlacement.Global))
            {
                var settings = _resourceManager.RegisterResource(entry.Resource.GetResourceType(), entry.Resource.Name);

                if (entry.Resource.Type == SiteResourceType.Script && entry.Resource.Location == SiteResourceLocation.Head)
                {
                    settings.AtHead();
                }
                else if (entry.Resource.Type == SiteResourceType.Script)
                {
                    settings.AtFoot();
                }
            }
        }

        await next();
    }

    // Without an address and with empty content, the resource manager writes an empty tag for it.
    private void DefineEmpty(SiteResource resource)
    {
        var definition = resource.Type == SiteResourceType.Script
            ? _resourceManager.InlineManifest.DefineScript(resource.Name)
            : _resourceManager.InlineManifest.DefineStyle(resource.Name);

        definition.SetInnerContent(string.Empty);
    }

    private void Define(SiteResourceEntry entry)
    {
        var resource = entry.Resource;

        var definition = resource.Type == SiteResourceType.Script
            ? _resourceManager.InlineManifest.DefineScript(resource.Name)
            : _resourceManager.InlineManifest.DefineStyle(resource.Name);

        // The address carries the version already, so the resource manager must not append another one.
        definition.SetUrl(entry.Url).ShouldAppendVersion(false);

        // A site stylesheet changes the theme's look, so it is written after the theme's own stylesheets. This filter
        // runs before the layout, so otherwise it would come first and the theme's rules would win over it.
        if (resource.Type == SiteResourceType.Stylesheet)
        {
            definition.SetPosition(ResourcePosition.Last);
        }

        if (resource.Dependencies is { Count: > 0 })
        {
            definition.SetDependencies([.. resource.Dependencies]);
        }
    }
}
