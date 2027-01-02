using CrestApps.OrchardCore.TenantHierarchy.Models;
using CrestApps.OrchardCore.TenantHierarchy.Services;
using CrestApps.OrchardCore.TenantHierarchy.ViewModels;
using Microsoft.AspNetCore.Authorization;
using Microsoft.AspNetCore.Http;
using Microsoft.AspNetCore.Mvc;
using OrchardCore.Modules;
using OrchardCore.Settings;

namespace CrestApps.OrchardCore.TenantHierarchy.Controllers;

/// <summary>
/// Where the page at the address of a suspended child tenant sends the people who run it: after they signed in, to what
/// brings it back, such as its payment. Nobody else learns anything about it here.
/// </summary>
[Authorize]
[Feature(TenantHierarchyConstants.Features.Parent)]
public sealed class SiteOwnerController : Controller
{
    private readonly ITenantHierarchyBroker _broker;
    private readonly IEnumerable<IChildTenantOwnerPageProvider> _pages;
    private readonly ISiteService _siteService;

    /// <summary>
    /// Initializes a new instance of the <see cref="SiteOwnerController"/> class.
    /// </summary>
    /// <param name="broker">Reads the child tenant.</param>
    /// <param name="pages">Know who runs a child tenant.</param>
    /// <param name="siteService">The settings of this site, for its name.</param>
    public SiteOwnerController(
        ITenantHierarchyBroker broker,
        IEnumerable<IChildTenantOwnerPageProvider> pages,
        ISiteService siteService)
    {
        _broker = broker;
        _pages = pages;
        _siteService = siteService;
    }

    /// <summary>
    /// Sends the person who runs a child tenant to the page that brings it back, or says what they can do.
    /// </summary>
    /// <param name="entryId">The registry entry of the child tenant.</param>
    [HttpGet(TenantHierarchyConstants.Routes.SiteOwner, Name = "SiteOwner")]
    public async Task<IActionResult> Index(string entryId)
    {
        Response.Headers.CacheControl = "no-cache, no-store";
        Response.Headers.Pragma = "no-cache";
        Response.Headers["X-Robots-Tag"] = "noindex";

        var model = new SiteOwnerViewModel { SiteName = (await _siteService.GetSiteSettingsAsync()).SiteName };

        if (await _broker.GetChildAsync(entryId) is not { } child || await FindPageAsync(child.Entry) is not { } page)
        {
            // A child tenant that doesn't exist and one of somebody else look the same.
            Response.StatusCode = StatusCodes.Status404NotFound;

            return View(model);
        }

        // Paying doesn't bring back what a person suspended.
        if (page.BringsItBack && child.State == ChildTenantRuntimeState.Suspended && child.Suspension?.CanBeLiftedByAutomation == true)
        {
            return Redirect(page.Url);
        }

        model.Name = child.Entry.DisplayName;
        model.SiteUrl = child.State == ChildTenantRuntimeState.Running ? child.Address : null;
        model.DetailsUrl = page.Url;

        return View(model);
    }

    private async Task<ChildTenantOwnerPage> FindPageAsync(ChildTenantEntry entry)
    {
        if (entry.Owner.IsEmpty)
        {
            return null;
        }

        foreach (var provider in _pages)
        {
            if (await provider.FindAsync(entry.Owner, User, HttpContext.RequestAborted) is { } page)
            {
                return page;
            }
        }

        return null;
    }
}
