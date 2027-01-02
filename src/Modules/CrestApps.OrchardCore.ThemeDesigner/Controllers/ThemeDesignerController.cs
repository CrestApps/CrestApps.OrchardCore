using CrestApps.OrchardCore.ThemeDesigner.Services;
using CrestApps.OrchardCore.ThemeDesigner.ViewModels;
using Microsoft.AspNetCore.Mvc;
using Microsoft.AspNetCore.Mvc.Localization;
using Microsoft.AspNetCore.Routing;
using Microsoft.Extensions.Localization;
using Microsoft.Extensions.Options;
using OrchardCore.Admin;
using OrchardCore.DisplayManagement;
using OrchardCore.DisplayManagement.Notify;
using OrchardCore.Navigation;

namespace CrestApps.OrchardCore.ThemeDesigner.Controllers;

/// <summary>
/// Design › Appearance and styling: the appearance profiles, which of them the site shows, and their published versions. The
/// pages always show the published admin, so a profile that breaks the admin can still be corrected here.
/// </summary>
[Admin]
public sealed class ThemeDesignerController : Controller
{
    private readonly IThemeProfileManager _profileManager;
    private readonly IThemeProfileItemManager _itemManager;
    private readonly IThemeProfilePublisher _publisher;
    private readonly INotifier _notifier;

    internal readonly IHtmlLocalizer H;
    internal readonly IStringLocalizer S;

    public ThemeDesignerController(
        IThemeProfileManager profileManager,
        IThemeProfileItemManager itemManager,
        IThemeProfilePublisher publisher,
        INotifier notifier,
        IHtmlLocalizer<ThemeDesignerController> htmlLocalizer,
        IStringLocalizer<ThemeDesignerController> stringLocalizer)
    {
        _profileManager = profileManager;
        _itemManager = itemManager;
        _publisher = publisher;
        _notifier = notifier;
        H = htmlLocalizer;
        S = stringLocalizer;
    }

    [Admin("appearance-and-styling", "ThemeDesignerIndex")]
    public async Task<IActionResult> Index(
        string search,
        PagerParameters pagerParameters,
        [FromServices] IOptions<PagerOptions> pagerOptions,
        [FromServices] IShapeFactory shapeFactory,
        [FromServices] IThemeShapeExplorer shapeExplorer,
        [FromServices] IThemeStarterDesignManager designManager)
    {
        if (!await _profileManager.CanDesignAsync())
        {
            return Forbid();
        }

        var pager = new Pager(pagerParameters, pagerOptions.Value);
        var profiles = await _profileManager.ListPageAsync(search, pager.GetStartIndex(), pager.PageSize);
        var routeData = new RouteData();

        if (!string.IsNullOrWhiteSpace(search))
        {
            routeData.Values.TryAdd(nameof(search), search);
        }

        return View(new ThemeProfilesViewModel
        {
            Search = search,
            Published = await _profileManager.GetPublishedSummaryAsync(),
            SiteItemCount = await _itemManager.CountSiteItemsAsync(),
            Themes = await shapeExplorer.GetActiveThemesAsync(),
            StarterDesigns = await designManager.CanApplyAsync() ? await designManager.GetDesignsAsync() : [],
            List = new AdminListContext<ThemeProfileSummary>
            {
                Source = profiles.Entries,
                Pager = await shapeFactory.PagerAsync(pager, profiles.TotalCount, routeData),
            },
        });
    }

    [Admin("appearance-and-styling/add-profile", "ThemeDesignerCreate")]
    public async Task<IActionResult> Create()
        => await _profileManager.CanDesignAsync() ? View("Settings", new ThemeProfileSettingsViewModel()) : Forbid();

    [HttpPost]
    [ActionName(nameof(Create))]
    [Admin("appearance-and-styling/add-profile", "ThemeDesignerCreate")]
    public async Task<IActionResult> CreatePost(ThemeProfileSettingsViewModel model)
    {
        if (!await _profileManager.CanDesignAsync())
        {
            return Forbid();
        }

        if (ModelState.IsValid)
        {
            var result = await _profileManager.CreateAsync(model.Name, model.Description);

            if (result.Succeeded)
            {
                await _notifier.SuccessAsync(H["The profile '{0}' is added. Visitors don't see it until you publish it.", model.Name.Trim()]);

                return RedirectToItems(result.Id);
            }

            AddErrors(result);
        }

        return View("Settings", model);
    }

    [Admin("appearance-and-styling/{profileId:length(26)}/duplicate", "ThemeDesignerDuplicate")]
    public async Task<IActionResult> Duplicate(string profileId)
    {
        if (!await _profileManager.CanDesignAsync())
        {
            return Forbid();
        }

        return await _profileManager.GetSummaryAsync(profileId) is { } profile
            ? View("Settings", new ThemeProfileSettingsViewModel
            {
                Name = S["Copy of {0}", profile.Name],
                Description = profile.Description,
                Profile = profile,
                IsDuplicate = true,
            })
            : NotFound();
    }

    [HttpPost]
    [ActionName(nameof(Duplicate))]
    [Admin("appearance-and-styling/{profileId:length(26)}/duplicate", "ThemeDesignerDuplicate")]
    public async Task<IActionResult> DuplicatePost(string profileId, ThemeProfileSettingsViewModel model)
    {
        if (!await _profileManager.CanDesignAsync())
        {
            return Forbid();
        }

        if (await _profileManager.GetSummaryAsync(profileId) is not { } profile)
        {
            return NotFound();
        }

        if (ModelState.IsValid)
        {
            var result = await _profileManager.DuplicateAsync(profileId, model.Name, model.Description);

            if (result.Succeeded)
            {
                await _notifier.SuccessAsync(H["'{0}' is copied to '{1}'. Visitors don't see it until you publish it.", profile.Name, model.Name.Trim()]);

                return RedirectToItems(result.Id);
            }

            AddErrors(result);
        }

        model.Profile = profile;
        model.IsDuplicate = true;

        return View("Settings", model);
    }

    [Admin("appearance-and-styling/{profileId:length(26)}/settings", "ThemeDesignerSettings")]
    public async Task<IActionResult> Settings(string profileId)
    {
        if (!await _profileManager.CanDesignAsync())
        {
            return Forbid();
        }

        return await _profileManager.GetSummaryAsync(profileId) is { } profile
            ? View(new ThemeProfileSettingsViewModel
            {
                Name = profile.Name,
                Description = profile.Description,
                Profile = profile,
            })
            : NotFound();
    }

    [HttpPost]
    [ActionName(nameof(Settings))]
    [Admin("appearance-and-styling/{profileId:length(26)}/settings", "ThemeDesignerSettings")]
    public async Task<IActionResult> SettingsPost(string profileId, ThemeProfileSettingsViewModel model)
    {
        if (!await _profileManager.CanDesignAsync())
        {
            return Forbid();
        }

        if (await _profileManager.GetSummaryAsync(profileId) is not { } profile)
        {
            return NotFound();
        }

        if (ModelState.IsValid)
        {
            var result = await _profileManager.UpdateAsync(profileId, model.Name, model.Description);

            if (result.Succeeded)
            {
                await _notifier.SuccessAsync(H["The profile is saved."]);

                return RedirectToAction(nameof(Index));
            }

            AddErrors(result);
        }

        model.Profile = profile;

        return View(model);
    }

    [HttpPost]
    [Admin("appearance-and-styling/{profileId:length(26)}/delete", "ThemeDesignerDelete")]
    public async Task<IActionResult> Delete(string profileId)
    {
        if (!await _profileManager.CanDesignAsync())
        {
            return Forbid();
        }

        var profile = await _profileManager.GetSummaryAsync(profileId);

        await _notifier.NotifyAsync(await _profileManager.DeleteAsync(profileId), H["The profile '{0}' is deleted.", profile?.Name]);

        return RedirectToAction(nameof(Index));
    }

    /// <summary>
    /// Lets the user see a profile while they browse the site, or the published site again.
    /// </summary>
    [HttpPost]
    [Admin("appearance-and-styling/preview", "ThemeDesignerPreview")]
    public async Task<IActionResult> Preview(string profileId, string returnUrl)
    {
        if (!await _profileManager.CanDesignAsync())
        {
            return Forbid();
        }

        var result = await _profileManager.SetPreviewAsync(profileId);

        await _notifier.NotifyAsync(result, string.IsNullOrEmpty(profileId)
            ? H["You see the published site while you browse."]
            : H["You see '{0}' while you browse the site. Everyone else sees the published site.", (await _profileManager.GetSummaryAsync(profileId))?.Name]);

        // The list says what went wrong; the site would look as if the preview was on.
        return result.Succeeded && !string.IsNullOrEmpty(returnUrl) && Url.IsLocalUrl(returnUrl)
            ? LocalRedirect(returnUrl)
            : RedirectToAction(nameof(Index));
    }

    [Admin("appearance-and-styling/{profileId:length(26)}/publish", "ThemeDesignerPublish")]
    public async Task<IActionResult> Publish(string profileId)
    {
        if (!await _profileManager.CanDesignAsync())
        {
            return Forbid();
        }

        return await _publisher.GetPlanAsync(profileId) is { } plan ? View(plan) : NotFound();
    }

    [HttpPost]
    [ActionName(nameof(Publish))]
    [Admin("appearance-and-styling/{profileId:length(26)}/publish", "ThemeDesignerPublish")]
    public async Task<IActionResult> PublishPost(string profileId, string token)
    {
        if (!await _profileManager.CanDesignAsync())
        {
            return Forbid();
        }

        var result = await _publisher.PublishAsync(profileId, token);

        await _notifier.NotifyAsync(result, H["Published. Everyone sees '{0}' now, and so do you.", (await _profileManager.GetSummaryAsync(profileId))?.Name]);

        return result.Succeeded
            ? RedirectToAction(nameof(Index))
            : RedirectToAction(nameof(Publish), new { profileId });
    }

    [HttpPost]
    [Admin("appearance-and-styling/unpublish", "ThemeDesignerUnpublish")]
    public async Task<IActionResult> Unpublish()
    {
        if (!await _profileManager.CanDesignAsync())
        {
            return Forbid();
        }

        await _notifier.NotifyAsync(await _publisher.UnpublishAsync(), H["No profile is published. Everyone sees the theme as it is, and so do you."]);

        return RedirectToAction(nameof(Index));
    }

    [Admin("appearance-and-styling/{profileId:length(26)}/versions", "ThemeDesignerVersions")]
    public async Task<IActionResult> Versions(
        string profileId,
        PagerParameters pagerParameters,
        [FromServices] IOptions<PagerOptions> pagerOptions,
        [FromServices] IShapeFactory shapeFactory)
    {
        if (!await _profileManager.CanDesignAsync())
        {
            return Forbid();
        }

        var pager = new Pager(pagerParameters, pagerOptions.Value);

        if (await _profileManager.GetSummaryAsync(profileId) is not { } profile ||
            await _publisher.ListVersionsAsync(profileId, pager.GetStartIndex(), pager.PageSize) is not { } page)
        {
            return NotFound();
        }

        var routeData = new RouteData();
        routeData.Values.TryAdd(nameof(profileId), profileId);

        return View(new ThemeProfileVersionsViewModel
        {
            Profile = profile,
            List = new AdminListContext<ThemeProfileVersionSummary>
            {
                Source = page.Versions,
                Pager = await shapeFactory.PagerAsync(pager, page.TotalCount, routeData),
            },
        });
    }

    [Admin("appearance-and-styling/{profileId:length(26)}/versions/{id}", "ThemeDesignerVersion")]
    public async Task<IActionResult> Version(string profileId, string id, [FromServices] IOptions<ThemeProfileItemOptions> itemOptions)
    {
        if (!await _profileManager.CanDesignAsync())
        {
            return Forbid();
        }

        if (await _publisher.GetVersionAsync(id) is not { } version ||
            version.ProfileId != profileId ||
            await _profileManager.GetAsync(profileId) is not { } profile)
        {
            return NotFound();
        }

        var summary = await _profileManager.GetSummaryAsync(profileId);
        var changes = await _publisher.CompareAsync(version);
        var different = changes.Select(change => change.ItemId).ToHashSet(StringComparer.Ordinal);

        return View(new ThemeProfileVersionViewModel
        {
            Profile = summary,
            Version = version,
            UnpublishedName = summary.IsPublished ? null : (await _profileManager.GetPublishedSummaryAsync())?.Name,
            IsLive = summary.IsPublished && profile.LastPublishedVersionId == version.VersionId,
            Changes = changes,
            List = new AdminListContext<ThemeProfileVersionItem>
            {
                Source = version.Items
                    .OrderBy(item => item.Kind, StringComparer.Ordinal)
                    .ThenBy(item => item.Name, StringComparer.OrdinalIgnoreCase)
                    .Select(item => new ThemeProfileVersionItem
                    {
                        ProfileId = profileId,
                        VersionId = version.VersionId,
                        Item = item,
                        Source = itemOptions.Value.Sources.GetValueOrDefault(item.Kind),
                        IsDifferent = different.Contains(item.ItemId),
                    })
                    .ToArray(),
            },
        });
    }

    [HttpPost]
    [Admin("appearance-and-styling/{profileId:length(26)}/versions/{id}/restore", "ThemeDesignerRestore")]
    public async Task<IActionResult> Restore(string profileId, string id, bool publish)
    {
        if (!await _profileManager.CanDesignAsync())
        {
            return Forbid();
        }

        var result = await _publisher.RestoreAsync(id, publish);

        await _notifier.NotifyAsync(result, publish
            ? H["The profile is what it was in that version. Everyone sees it now, and so do you."]
            : H["The profile is what it was in that version. Visitors see it when you publish it."]);

        return publish && result.Succeeded ? RedirectToAction(nameof(Index)) : RedirectToItems(profileId);
    }

    [HttpPost]
    [Admin("appearance-and-styling/{profileId:length(26)}/versions/{id}/restore-item", "ThemeDesignerRestoreItem")]
    public async Task<IActionResult> RestoreItem(string profileId, string id, string itemId)
    {
        if (!await _profileManager.CanDesignAsync())
        {
            return Forbid();
        }

        await _notifier.NotifyAsync(await _publisher.RestoreItemAsync(id, itemId), H["The item is what it was in that version. Visitors see it when you publish the profile."]);

        return RedirectToAction(nameof(Version), new { profileId, id });
    }

    private void AddErrors(ThemeDesignResult result)
    {
        foreach (var error in result.Errors)
        {
            ModelState.AddModelError(nameof(ThemeProfileSettingsViewModel.Name), error);
        }
    }

    private RedirectToActionResult RedirectToItems(string profileId)
        => RedirectToAction("Index", "ThemeProfileItems", new { profileId });
}
