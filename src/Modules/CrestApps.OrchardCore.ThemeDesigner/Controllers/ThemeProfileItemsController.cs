using CrestApps.OrchardCore.ThemeDesigner.Models;
using CrestApps.OrchardCore.ThemeDesigner.Services;
using CrestApps.OrchardCore.ThemeDesigner.StarterDesigns;
using CrestApps.OrchardCore.ThemeDesigner.ViewModels;
using Microsoft.AspNetCore.Mvc;
using Microsoft.AspNetCore.Mvc.Localization;
using Microsoft.AspNetCore.Mvc.Rendering;
using Microsoft.AspNetCore.Routing;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.Localization;
using Microsoft.Extensions.Options;
using OrchardCore.Admin;
using OrchardCore.DisplayManagement;
using OrchardCore.DisplayManagement.ModelBinding;
using OrchardCore.DisplayManagement.Notify;
using OrchardCore.Navigation;
using OrchardCore.Routing;

namespace CrestApps.OrchardCore.ThemeDesigner.Controllers;

/// <summary>
/// The page of an appearance profile: its items, and what the site has of its own underneath. Nothing here changes what
/// visitors see, except removing something from the site.
/// </summary>
[Admin]
public sealed class ThemeProfileItemsController : Controller
{
    private const string SaveAndContinue = "SaveAndContinue";

    private readonly IThemeProfileManager _profileManager;
    private readonly IThemeProfileItemManager _itemManager;
    private readonly IThemeFileTemplates _fileTemplates;
    private readonly IThemeShapeExplorer _shapeExplorer;
    private readonly IDisplayManager<ThemeProfileItem> _itemDisplayManager;
    private readonly IUpdateModelAccessor _updateModelAccessor;
    private readonly INotifier _notifier;

    internal readonly IHtmlLocalizer H;
    internal readonly IStringLocalizer S;

    public ThemeProfileItemsController(
        IThemeProfileManager profileManager,
        IThemeProfileItemManager itemManager,
        IThemeFileTemplates fileTemplates,
        IThemeShapeExplorer shapeExplorer,
        IDisplayManager<ThemeProfileItem> itemDisplayManager,
        IUpdateModelAccessor updateModelAccessor,
        INotifier notifier,
        IHtmlLocalizer<ThemeProfileItemsController> htmlLocalizer,
        IStringLocalizer<ThemeProfileItemsController> stringLocalizer)
    {
        _profileManager = profileManager;
        _itemManager = itemManager;
        _fileTemplates = fileTemplates;
        _shapeExplorer = shapeExplorer;
        _itemDisplayManager = itemDisplayManager;
        _updateModelAccessor = updateModelAccessor;
        _notifier = notifier;
        H = htmlLocalizer;
        S = stringLocalizer;
    }

    [Admin("appearance-and-styling/{profileId:length(26)}", "ThemeProfileItemsIndex")]
    public async Task<IActionResult> Index(
        string profileId,
        string search,
        string kind,
        ThemeProfileItemShow show,
        PagerParameters pagerParameters,
        [FromServices] IOptions<PagerOptions> pagerOptions,
        [FromServices] IShapeFactory shapeFactory,
        [FromServices] IOptions<ThemeSiteWidgetsOptions> siteWidgetsOptions,
        [FromServices] IThemeStarterDesignManager designManager,
        [FromServices] IServiceProvider serviceProvider)
    {
        if (!await _profileManager.CanDesignAsync())
        {
            return Forbid();
        }

        if (await _profileManager.GetSummaryAsync(profileId) is not { } profile)
        {
            return NotFound();
        }

        // The profile someone opens is the one they work on, also for the AI.
        if (!profile.IsCurrent)
        {
            await serviceProvider.GetRequiredService<ThemeProfileSelection>().SelectAsync(profileId);
        }

        kind = string.IsNullOrEmpty(kind) ? null : kind;

        var sources = await _itemManager.ListSourcesAsync();
        var pager = new Pager(pagerParameters, pagerOptions.Value);
        var rows = await _itemManager.ListPageAsync(profileId, search, kind, show, pager.Page, pager.PageSize);
        var routeData = new RouteData();

        routeData.Values.TryAdd(nameof(profileId), profileId);

        if (!string.IsNullOrWhiteSpace(search))
        {
            routeData.Values.TryAdd(nameof(search), search);
        }

        if (kind is not null)
        {
            routeData.Values.TryAdd(nameof(kind), kind);
        }

        if (show != ThemeProfileItemShow.All)
        {
            routeData.Values.TryAdd(nameof(show), show.ToString());
        }

        // Taking out the last item of the last page leaves that page empty.
        if (rows.TotalCount > 0 && pager.GetStartIndex() >= rows.TotalCount)
        {
            pager.Page = (rows.TotalCount - 1) / pager.PageSize + 1;
        }

        // An edited or taken out item leads back to the list as it was filtered.
        var returnUrl = Request.QueryString.HasValue ? Request.PathBase + Request.Path + Request.QueryString : null;

        foreach (var row in rows.Entries)
        {
            row.ReturnUrl = returnUrl;
        }

        // Every profile can show the site's own widgets, so they aren't items of this one.
        var showsSiteWidgets = (kind is null or ThemeProfileItemKinds.Widget) && sources.Any(source => source.Name == ThemeProfileItemKinds.Widget);

        var siteWidgetZones = showsSiteWidgets && serviceProvider.GetService<ThemeLayers>() is { } layers ? await layers.ListSiteWidgetZonesAsync() : [];
        var content = await _profileManager.GetAsync(profileId);
        var designs = await designManager.CanApplyAsync() ? await designManager.GetDesignsAsync() : [];
        var zones = siteWidgetZones.Count > 0 && serviceProvider.GetService<ThemeZones>() is { } themeZones ? await themeZones.GetZonesAsync(content?.Items) : null;

        return View(new ThemeProfileItemsViewModel
        {
            Profile = profile,
            ReturnUrl = returnUrl,
            SiteWidgetCount = siteWidgetZones.Count,
            SiteWidgetZonesNotShown = zones is null ? [] : siteWidgetZones.Where(zone => zone.Length > 0 && !zones.IsShown(zone)).Distinct(StringComparer.OrdinalIgnoreCase).ToArray(),
            LeavesOutFooterWidgets = StarterDesignFooter.LeavesOutWidgets(content?.StarterDesign),
            HasSiteWidgetsPage = siteWidgetsOptions.Value.HasSiteWidgetsPage,
            Search = search,
            Kind = kind,
            Show = show,
            Sources = sources,
            StarterDesigns = designs,
            AppliedDesignName = designs.FirstOrDefault(design => string.Equals(design.Name, content?.StarterDesign?.Name, StringComparison.OrdinalIgnoreCase))?.Name,
            List = new AdminListContext<ThemeProfileItemRow>
            {
                Source = rows.Entries,
                Pager = await shapeFactory.PagerAsync(pager, rows.TotalCount, routeData),
                ToolbarActions = await shapeFactory.CreateAsync("ThemeProfileItemsFilters", Arguments.From(new { Sources = sources, Kind = kind, Show = show })),

                // Nothing can be done to several items the profile doesn't have any more, so they can't be selected either.
                ShowSelectAll = show != ThemeProfileItemShow.TakenOut,
                BulkActions =
                [
                    new SelectListItem(S["Take out of the profile"], nameof(ThemeProfileItemsBulkAction.Remove)),
                    new SelectListItem(S["Undo unpublished changes"], nameof(ThemeProfileItemsBulkAction.Revert)),
                    new SelectListItem(S["Copy into the profile"], nameof(ThemeProfileItemsBulkAction.Copy)),
                ],
            },
        });
    }

    [HttpPost]
    [ActionName(nameof(Index))]
    [FormValueRequired("submit.BulkAction")]
    [Admin("appearance-and-styling/{profileId:length(26)}", "ThemeProfileItemsIndex")]
    public async Task<IActionResult> IndexBulkPost(string profileId, ThemeProfileItemsBulkAction bulkAction, string[] itemIds)
    {
        if (!await _profileManager.CanDesignAsync())
        {
            return Forbid();
        }

        // Taking out: templates first, because a stylesheet or script can only go once no template asks for it. Adding:
        // the other way around, for the same reason.
        var rows = (await _itemManager.GetRowsAsync(profileId, itemIds ?? []))
            .OrderBy(row => ThemeProfileItemKinds.IsTemplate(row.Item.Kind) == (bulkAction == ThemeProfileItemsBulkAction.Copy))
            .ToArray();
        var changed = 0;

        foreach (var row in rows)
        {
            var result = bulkAction switch
            {
                ThemeProfileItemsBulkAction.Remove when row.IsInProfile => await _itemManager.RemoveAsync(profileId, row.Item.ItemId),
                ThemeProfileItemsBulkAction.Revert when row.IsInProfile && row.Status is not null => await _itemManager.RevertAsync(profileId, row.Item.ItemId),
                ThemeProfileItemsBulkAction.Copy when !row.IsInProfile => await _itemManager.CopyFromSiteAsync(profileId, row.Item.Kind, row.Item.Name),
                _ => null,
            };

            if (result?.Succeeded == true)
            {
                changed++;
            }
            else if (result is not null)
            {
                await _notifier.NotifyAsync(result, null);
            }
        }

        if (changed > 0)
        {
            await _notifier.SuccessAsync(bulkAction switch
            {
                ThemeProfileItemsBulkAction.Remove => H.Plural(changed, "1 item is taken out of the profile.", "{0} items are taken out of the profile."),
                ThemeProfileItemsBulkAction.Revert => H.Plural(changed, "1 item is as it was last published.", "{0} items are as they were last published."),
                _ => H.Plural(changed, "1 item is copied into the profile.", "{0} items are copied into the profile."),
            });
        }
        else if (rows.Length > 0)
        {
            await _notifier.WarningAsync(H["That does nothing to the chosen items."]);
        }

        return RedirectToIndex(profileId);
    }

    [Admin("appearance-and-styling/{profileId:length(26)}/files", "ThemeProfileItemsFiles")]
    public async Task<IActionResult> Files(
        string profileId,
        ThemeDesignScope? scope,
        string place,
        string search,
        ThemeFileTemplateShow show,
        PagerParameters pagerParameters,
        [FromServices] IOptions<PagerOptions> pagerOptions,
        [FromServices] IShapeFactory shapeFactory)
    {
        var scopes = new List<ThemeDesignScope>();

        foreach (var candidate in new[] { ThemeDesignScope.Site, ThemeDesignScope.Admin })
        {
            if (await _itemManager.CanManageAsync(ThemeProfileItemKinds.GetTemplateKind(candidate)))
            {
                scopes.Add(candidate);
            }
        }

        if (scopes.Count == 0 || (scope is not null && !scopes.Contains(scope.Value)))
        {
            return Forbid();
        }

        if (await _profileManager.GetSummaryAsync(profileId) is not { } profile)
        {
            return NotFound();
        }

        scope ??= scopes[0];

        // The themes of the front end and of the admin differ, so the place may not go with the side that was chosen.
        var places = await _fileTemplates.ListPlacesAsync(scope.Value);
        var chosen = places.FirstOrDefault(candidate => string.Equals(candidate.Value, place, StringComparison.OrdinalIgnoreCase));
        place = (chosen ?? (places.Count > 0 ? places[0] : null))?.Value;

        var pager = new Pager(pagerParameters, pagerOptions.Value);
        var files = await _fileTemplates.ListPageAsync(profileId, scope.Value, place, search, show, pager.GetStartIndex(), pager.PageSize);
        var routeData = new RouteData();

        routeData.Values.TryAdd(nameof(profileId), profileId);
        routeData.Values.TryAdd(nameof(scope), scope.ToString());
        routeData.Values.TryAdd(nameof(place), place);

        if (!string.IsNullOrWhiteSpace(search))
        {
            routeData.Values.TryAdd(nameof(search), search);
        }

        if (show != ThemeFileTemplateShow.All)
        {
            routeData.Values.TryAdd(nameof(show), show.ToString());
        }

        return View(new ThemeFileTemplatesViewModel
        {
            Profile = profile,
            Search = search,
            List = new AdminListContext<ThemeFileTemplate>
            {
                Source = files.Entries,
                Pager = await shapeFactory.PagerAsync(pager, files.TotalCount, routeData),
                ToolbarActions = await shapeFactory.CreateAsync("ThemeFileTemplatesFilters", Arguments.From(new { Scopes = scopes, Scope = scope.Value, Places = places, Place = place, Show = show })),
            },
        });
    }

    [Admin("appearance-and-styling/{profileId:length(26)}/files/view", "ThemeProfileItemsViewFile")]
    public async Task<IActionResult> ViewFile(string profileId, ThemeDesignScope scope, string place, string name)
    {
        var kind = ThemeProfileItemKinds.GetTemplateKind(scope);

        if (!await _itemManager.CanManageAsync(kind))
        {
            return Forbid();
        }

        if (await _profileManager.GetSummaryAsync(profileId) is not { } profile || await _fileTemplates.FindAsync(profileId, scope, place, name) is not { } file)
        {
            return NotFound();
        }

        return View(new ThemeFileTemplateViewModel
        {
            Profile = profile,
            File = file,
            Template = await _itemManager.GetAsync(profileId, file.ProfileItemId) ?? await _itemManager.GetSiteItemAsync(kind, file.Name),
        });
    }

    [Admin("appearance-and-styling/{profileId:length(26)}/add/{kind}", "ThemeProfileItemsCreate")]
    public async Task<IActionResult> Create(string profileId, string kind, string place, string file, string returnUrl)
    {
        if (!await _itemManager.CanManageAsync(kind))
        {
            return Forbid();
        }

        if (await PrepareAsync(profileId, kind) is not { } viewModel)
        {
            return NotFound();
        }

        viewModel.IsNew = true;
        viewModel.ReturnUrl = GetReturnUrl(returnUrl);
        viewModel.Item = new ThemeProfileItem { Kind = kind };
        viewModel.File = await FindFileAsync(profileId, kind, place, file);

        if (viewModel.File is { } source)
        {
            // Another template can start from the file when its own name is taken.
            viewModel.Item.Name = source.ProfileItemId is null ? source.Name : null;
            viewModel.Item.Description = source.IsLiquid ? S["Started from {0} ({1})", source.ExtensionName, source.RelativePath] : null;
            viewModel.Item.Content = source.IsLiquid ? source.Content : null;
        }

        viewModel.Editor = await _itemDisplayManager.BuildEditorAsync(viewModel.Item, _updateModelAccessor.ModelUpdater, isNew: true);

        return View(nameof(Edit), viewModel);
    }

    [HttpPost]
    [ActionName(nameof(Create))]
    [Admin("appearance-and-styling/{profileId:length(26)}/add/{kind}", "ThemeProfileItemsCreate")]
    public async Task<IActionResult> CreatePost(string profileId, string kind, [FromQuery] string place, [FromQuery] string file, [FromQuery] string returnUrl, [FromForm(Name = "submit")] string submit)
    {
        if (!await _itemManager.CanManageAsync(kind))
        {
            return Forbid();
        }

        if (await PrepareAsync(profileId, kind) is not { } viewModel)
        {
            return NotFound();
        }

        viewModel.IsNew = true;
        viewModel.ReturnUrl = GetReturnUrl(returnUrl);
        viewModel.Item = new ThemeProfileItem { Kind = kind };
        viewModel.File = await FindFileAsync(profileId, kind, place, file);
        viewModel.Editor = await _itemDisplayManager.UpdateEditorAsync(viewModel.Item, _updateModelAccessor.ModelUpdater, isNew: true);

        return await SaveAsync(viewModel, submit);
    }

    [Admin("appearance-and-styling/{profileId:length(26)}/edit/{itemId}", "ThemeProfileItemsEdit")]
    public async Task<IActionResult> Edit(string profileId, string itemId, string place, string file, string returnUrl)
    {
        if (!await _profileManager.CanDesignAsync())
        {
            return Forbid();
        }

        if (await _itemManager.GetAsync(profileId, itemId) is not { } item || await PrepareAsync(profileId, item.Kind) is not { } viewModel)
        {
            return NotFound();
        }

        if (item.Hidden)
        {
            return RedirectToAction(nameof(SiteItem), new { profileId, kind = item.Kind, name = item.Name });
        }

        viewModel.Item = item;
        viewModel.Name = item.Name;
        viewModel.ReturnUrl = GetReturnUrl(returnUrl);
        viewModel.Revision = item.Revision;
        viewModel.File = await FindFileAsync(profileId, item.Kind, place, file);

        if (viewModel.File is { IsLiquid: true, Content: not null } source)
        {
            item.Content = source.Content;
        }

        viewModel.Editor = await _itemDisplayManager.BuildEditorAsync(item, _updateModelAccessor.ModelUpdater, isNew: false);

        return View(viewModel);
    }

    [HttpPost]
    [ActionName(nameof(Edit))]
    [Admin("appearance-and-styling/{profileId:length(26)}/edit/{itemId}", "ThemeProfileItemsEdit")]
    public async Task<IActionResult> EditPost(
        string profileId,
        string itemId,
        [FromQuery] string place,
        [FromQuery] string file,
        [FromQuery] string returnUrl,
        [FromForm] string revision,
        [FromForm(Name = "submit")] string submit,
        [FromForm] bool addBack = false)
    {
        if (!await _profileManager.CanDesignAsync())
        {
            return Forbid();
        }

        var item = await _itemManager.GetAsync(profileId, itemId);

        // Someone may have taken it out after the page was opened. What was entered isn't lost: saving says so, and saving
        // again adds the item back.
        if (item is null)
        {
            item = await GetLastSavedAsync(profileId, itemId);
            revision = addBack ? null : item?.Revision;
        }

        if (item is not { Hidden: false } || await PrepareAsync(profileId, item.Kind) is not { } viewModel)
        {
            return NotFound();
        }

        viewModel.Item = item;
        viewModel.Name = item.Name;
        viewModel.ReturnUrl = GetReturnUrl(returnUrl);
        viewModel.Revision = revision;
        viewModel.File = await FindFileAsync(profileId, item.Kind, place, file);
        viewModel.Editor = await _itemDisplayManager.UpdateEditorAsync(item, _updateModelAccessor.ModelUpdater, isNew: false);

        return await SaveAsync(viewModel, submit);
    }

    [Admin("appearance-and-styling/{profileId:length(26)}/compare/{itemId}", "ThemeProfileItemsCompare")]
    public async Task<IActionResult> Compare(string profileId, string itemId)
    {
        if (!await _profileManager.CanDesignAsync())
        {
            return Forbid();
        }

        if (await _profileManager.GetSummaryAsync(profileId) is not { } profile || await _itemManager.GetAsync(profileId, itemId) is not { } item)
        {
            return NotFound();
        }

        return View(new ThemeProfileItemCompareViewModel
        {
            Profile = profile,
            Item = item,
            Published = await _itemManager.GetPublishedAsync(profileId, itemId),
            Site = await _itemManager.GetSiteItemAsync(item.Kind, item.Name),
        });
    }

    [HttpPost]
    [Admin("appearance-and-styling/{profileId:length(26)}/remove/{itemId}", "ThemeProfileItemsRemove")]
    public async Task<IActionResult> Remove(string profileId, string itemId, string returnUrl)
        => await ChangeAsync(profileId, () => _itemManager.RemoveAsync(profileId, itemId), H["The item is taken out of the profile."], returnUrl);

    [HttpPost]
    [Admin("appearance-and-styling/{profileId:length(26)}/revert/{itemId}", "ThemeProfileItemsRevert")]
    public async Task<IActionResult> Revert(string profileId, string itemId, string returnUrl)
        => await ChangeAsync(profileId, () => _itemManager.RevertAsync(profileId, itemId), H["The item is as it was last published."], returnUrl);

    [HttpPost]
    [Admin("appearance-and-styling/{profileId:length(26)}/revert", "ThemeProfileItemsRevertAll")]
    public async Task<IActionResult> RevertAll(string profileId)
        => await ChangeAsync(profileId, () => _itemManager.RevertAllAsync(profileId), H["The profile is as it was last published."]);

    [Admin("appearance-and-styling/{profileId:length(26)}/site-item", "ThemeProfileItemsSiteItem")]
    public async Task<IActionResult> SiteItem(string profileId, string kind, string name)
    {
        if (!await _itemManager.CanManageAsync(kind))
        {
            return Forbid();
        }

        if (await PrepareAsync(profileId, kind) is not { } prepared || await _itemManager.GetSiteItemAsync(kind, name) is not { } item)
        {
            return NotFound();
        }

        return View(new ThemeSiteItemViewModel
        {
            Profile = prepared.Profile,
            Source = prepared.Source,
            Item = item,
            ProfileItem = new ThemeProfileContent((await _profileManager.GetAsync(profileId))?.Items ?? []).Find(item.Kind, item.Name),
        });
    }

    [HttpPost]
    [Admin("appearance-and-styling/{profileId:length(26)}/site-item/copy", "ThemeProfileItemsCopy")]
    public async Task<IActionResult> Copy(string profileId, string kind, string name)
    {
        if (!await _profileManager.CanDesignAsync())
        {
            return Forbid();
        }

        var result = await _itemManager.CopyFromSiteAsync(profileId, kind, name);

        await _notifier.NotifyAsync(result, H["'{0}' is copied into the profile. Change it here: the site's own stays as it is.", name]);

        return result.Succeeded
            ? RedirectToAction(nameof(Edit), new { profileId, itemId = result.Id })
            : RedirectToIndex(profileId);
    }

    [HttpPost]
    [Admin("appearance-and-styling/{profileId:length(26)}/site-item/leave-out", "ThemeProfileItemsHide")]
    public async Task<IActionResult> Hide(string profileId, string kind, string name)
        => await ChangeAsync(profileId, () => _itemManager.HideAsync(profileId, kind, name), H["The profile leaves '{0}' out. Visitors keep getting it until you publish the profile.", name]);

    [HttpPost]
    [Admin("appearance-and-styling/{profileId:length(26)}/site-item/remove", "ThemeProfileItemsRemoveFromSite")]
    public async Task<IActionResult> RemoveFromSite(string profileId, string kind, string name)
        => await ChangeAsync(profileId, () => _itemManager.RemoveFromSiteAsync(kind, name), H["'{0}' is removed from the site.", name]);

    [Admin("appearance-and-styling/{profileId:length(26)}/history/{itemId}", "ThemeProfileItemsHistory")]
    public async Task<IActionResult> History(
        string profileId,
        string itemId,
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
            await _itemManager.ListVersionsAsync(profileId, itemId, pager.GetStartIndex(), pager.PageSize) is not { } page)
        {
            return NotFound();
        }

        var current = await _itemManager.GetAsync(profileId, itemId);

        if ((current ?? await GetLastSavedAsync(profileId, itemId)) is not { } item)
        {
            return NotFound();
        }

        var routeData = new RouteData();
        routeData.Values.TryAdd(nameof(profileId), profileId);
        routeData.Values.TryAdd(nameof(itemId), itemId);

        return View(new ThemeProfileItemHistoryViewModel
        {
            Profile = profile,
            Item = item,
            IsTakenOut = current is null,
            TakesPlace = current is null &&
                (await _itemManager.ListSourcesAsync()).Any(source => source.Name == item.Kind && source.HasUniqueNames) &&
                new ThemeProfileContent((await _profileManager.GetAsync(profileId))?.Items).Find(item.Kind, item.Name) is not null,
            List = new AdminListContext<ThemeProfileItemVersionSummary>
            {
                Source = page.Versions,
                Pager = await shapeFactory.PagerAsync(pager, page.TotalCount, routeData),
            },
        });
    }

    [Admin("appearance-and-styling/{profileId:length(26)}/history/{itemId}/{id}", "ThemeProfileItemsVersion")]
    public async Task<IActionResult> Version(string profileId, string itemId, string id)
    {
        if (!await _profileManager.CanDesignAsync())
        {
            return Forbid();
        }

        if (await _profileManager.GetSummaryAsync(profileId) is not { } profile ||
            await _itemManager.GetVersionAsync(id) is not { } version ||
            version.ProfileId != profileId ||
            version.Item.ItemId != itemId)
        {
            return NotFound();
        }

        return View(new ThemeProfileItemVersionViewModel
        {
            Profile = profile,
            Version = version,
            Current = await _itemManager.GetAsync(profileId, itemId),
        });
    }

    [HttpPost]
    [Admin("appearance-and-styling/{profileId:length(26)}/history/{itemId}/{id}/roll-back", "ThemeProfileItemsRollBack")]
    public async Task<IActionResult> RollBack(string profileId, string itemId, string id)
    {
        if (!await _profileManager.CanDesignAsync())
        {
            return Forbid();
        }

        await _notifier.NotifyAsync(await _itemManager.RollBackAsync(id), H["The item is rolled back. Visitors see it when you publish the profile."]);

        return RedirectToAction(nameof(History), new { profileId, itemId });
    }

    private async Task<IActionResult> SaveAsync(ThemeProfileItemEditViewModel viewModel, string submit)
    {
        var item = viewModel.Item;
        var profileId = viewModel.Profile.ProfileId;

        if (!ModelState.IsValid)
        {
            return View(nameof(Edit), viewModel);
        }

        // A template by another name doesn't replace the file, so it isn't compared with it later.
        if (viewModel.File is { } file)
        {
            item.Origin = string.Equals(file.Name, item.Name, StringComparison.OrdinalIgnoreCase) ? file.Origin : null;
        }

        var result = await _itemManager.SaveAsync(profileId, item, viewModel.IsNew ? null : viewModel.Revision);

        if (!result.Succeeded)
        {
            foreach (var error in result.Errors)
            {
                ModelState.AddModelError(string.Empty, error);
            }

            if (result.IsConflict)
            {
                // Saving again replaces the newer change, now that the user knows about it.
                viewModel.HasConflict = true;
                viewModel.Revision = (await _itemManager.GetAsync(profileId, item.ItemId))?.Revision;
            }

            return View(nameof(Edit), viewModel);
        }

        // Leaving the theme's own stylesheets and scripts out can be what the designer wants, so it is only pointed out.
        if (ThemeProfileItemKinds.IsTemplate(item.Kind) &&
            item.Name.StartsWith("Layout", StringComparison.OrdinalIgnoreCase) &&
            await _shapeExplorer.GetShapeSourceAsync(ThemeProfileItemKinds.GetScope(item.Kind), "Layout") is { Content: not null } themeLayout &&
            ThemeResourceTags.GetDropped(themeLayout.Content, item.Content) is { Count: > 0 } dropped)
        {
            await _notifier.WarningAsync(H["The theme's own layout loads {0}, and this one doesn't. Menus, pagers and content may lose their styling. Preview the site before you publish.", string.Join(", ", dropped)]);
        }

        await _notifier.SuccessAsync(viewModel.Profile.IsPublished
            ? H["'{0}' is saved. Visitors see the change when you publish the profile again.", item.Name]
            : H["'{0}' is saved. Visitors see it when you publish the profile.", item.Name]);

        return submit == SaveAndContinue
            ? RedirectToAction(nameof(Edit), new { profileId, itemId = result.Id, returnUrl = viewModel.ReturnUrl })
            : RedirectBack(profileId, viewModel.ReturnUrl);
    }

    private async Task<IActionResult> ChangeAsync(string profileId, Func<Task<ThemeDesignResult>> change, LocalizedHtmlString success, string returnUrl = null)
    {
        if (!await _profileManager.CanDesignAsync())
        {
            return Forbid();
        }

        await _notifier.NotifyAsync(await change(), success);

        return RedirectBack(profileId, GetReturnUrl(returnUrl));
    }

    private async Task<ThemeProfileItemEditViewModel> PrepareAsync(string profileId, string kind)
        => await _profileManager.GetSummaryAsync(profileId) is { } profile &&
            (await _itemManager.ListSourcesAsync()).FirstOrDefault(source => source.Name == kind) is { } source
                ? new ThemeProfileItemEditViewModel { Profile = profile, Source = source }
                : null;

    // Gets an item that was taken out of the profile as it was last saved.
    private async Task<ThemeProfileItem> GetLastSavedAsync(string profileId, string itemId)
        => await _itemManager.ListVersionsAsync(profileId, itemId, 0, 1) is { Versions: [var newest, ..] } &&
            await _itemManager.GetVersionAsync(newest.VersionId) is { } version
                ? version.Item.Clone()
                : null;

    private async Task<ThemeFileTemplate> FindFileAsync(string profileId, string kind, string place, string file)
        => ThemeProfileItemKinds.IsTemplate(kind) && !string.IsNullOrEmpty(file)
            ? await _fileTemplates.FindAsync(profileId, ThemeProfileItemKinds.GetScope(kind), place, file)
            : null;

    // Only an address of this site is followed.
    private string GetReturnUrl(string returnUrl)
        => Url.IsLocalUrl(returnUrl) ? returnUrl : null;

    private IActionResult RedirectBack(string profileId, string returnUrl)
        => returnUrl is null ? RedirectToIndex(profileId) : LocalRedirect(returnUrl);

    private RedirectToActionResult RedirectToIndex(string profileId)
        => RedirectToAction(nameof(Index), new { profileId });
}
