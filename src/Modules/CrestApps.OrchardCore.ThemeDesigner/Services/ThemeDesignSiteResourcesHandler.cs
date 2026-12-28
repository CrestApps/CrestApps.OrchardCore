using CrestApps.OrchardCore.SiteResources.Models;
using CrestApps.OrchardCore.SiteResources.Services;
using Microsoft.AspNetCore.Http;
using OrchardCore.ResourceManagement;

namespace CrestApps.OrchardCore.ThemeDesigner.Services;

/// <summary>
/// Gives a designer previewing their draft the draft's stylesheets and scripts instead of the published ones.
/// </summary>
internal sealed class ThemeDesignSiteResourcesHandler : ISiteResourcesHandler
{
    private readonly ThemeDesignPreview _preview;
    private readonly IHttpContextAccessor _httpContextAccessor;
    private readonly IResourceManager _resourceManager;

    public ThemeDesignSiteResourcesHandler(
        ThemeDesignPreview preview,
        IHttpContextAccessor httpContextAccessor,
        IResourceManager resourceManager)
    {
        _preview = preview;
        _httpContextAccessor = httpContextAccessor;
        _resourceManager = resourceManager;
    }

    public async Task ResolvingAsync(SiteResourcesResolvingContext context)
    {
        var draft = await _preview.GetDraftAsync();

        if (draft is null || draft.Resources.Count == 0)
        {
            return;
        }

        var pathBase = _httpContextAccessor.HttpContext?.Request.PathBase.Value ?? string.Empty;

        foreach (var change in draft.Resources)
        {
            context.Entries.RemoveAll(entry => string.Equals(entry.Resource.Name, change.Name, StringComparison.OrdinalIgnoreCase));

            if (!change.Removed && change.Resource is not null)
            {
                context.Entries.Add(new SiteResourceEntry(
                    change.Resource,
                    SiteResourceService.GetUrl(pathBase, ThemeDesignerConstants.DraftResourcesRoutePrefix, change.Resource)));

                // The page isn't given a resource that is turned off or kept for the other side or another theme, and
                // only published ones are then defined empty. A template asking for a draft one by name would fail.
                if (!change.Resource.IsOfferedTo(context.IsAdmin, context.ThemeId))
                {
                    DefineEmpty(change.Resource);
                }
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
