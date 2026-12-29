using CrestApps.Core.Services;
using CrestApps.OrchardCore.Core.Validation;
using CrestApps.OrchardCore.SiteResources.Models;
using CrestApps.OrchardCore.ThemeDesigner.Models;
using CrestApps.OrchardCore.ThemeDesigner.Services;
using CrestApps.OrchardCore.ThemeDesigner.ViewModels;
using Microsoft.AspNetCore.Mvc;
using Microsoft.AspNetCore.Mvc.Localization;
using Microsoft.AspNetCore.Mvc.Rendering;
using Microsoft.AspNetCore.Routing;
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
/// Design › Customizations: every live template and site resource with the signed-in designer's draft
/// changes, to edit, compare, publish, restore or drop. The pages always show the published admin, so a draft that
/// breaks the admin can still be discarded here.
/// </summary>
[Admin]
public sealed class ThemeDesignerController : Controller
{
    private const string SaveAndContinue = "SaveAndContinue";

    private readonly IThemeDesignDraftService _draftService;
    private readonly IThemeDesignOverview _overview;
    private readonly IThemeDesignPublisher _publisher;
    private readonly IThemeDesignHistory _history;
    private readonly IThemeShapeExplorer _shapeExplorer;
    private readonly IThemeFileTemplates _fileTemplates;
    private readonly INamedCatalogManager<SiteResource> _resourceManager;
    private readonly IDisplayManager<ThemeTemplateEditViewModel> _templateDisplayManager;
    private readonly IDisplayManager<SiteResource> _resourceDisplayManager;
    private readonly IUpdateModelAccessor _updateModelAccessor;
    private readonly INotifier _notifier;

    internal readonly IHtmlLocalizer H;
    internal readonly IStringLocalizer S;

    public ThemeDesignerController(
        IThemeDesignDraftService draftService,
        IThemeDesignOverview overview,
        IThemeDesignPublisher publisher,
        IThemeDesignHistory history,
        IThemeShapeExplorer shapeExplorer,
        IThemeFileTemplates fileTemplates,
        INamedCatalogManager<SiteResource> resourceManager,
        IDisplayManager<ThemeTemplateEditViewModel> templateDisplayManager,
        IDisplayManager<SiteResource> resourceDisplayManager,
        IUpdateModelAccessor updateModelAccessor,
        INotifier notifier,
        IHtmlLocalizer<ThemeDesignerController> htmlLocalizer,
        IStringLocalizer<ThemeDesignerController> stringLocalizer)
    {
        _draftService = draftService;
        _overview = overview;
        _publisher = publisher;
        _history = history;
        _shapeExplorer = shapeExplorer;
        _fileTemplates = fileTemplates;
        _resourceManager = resourceManager;
        _templateDisplayManager = templateDisplayManager;
        _resourceDisplayManager = resourceDisplayManager;
        _updateModelAccessor = updateModelAccessor;
        _notifier = notifier;
        H = htmlLocalizer;
        S = stringLocalizer;
    }

    [Admin("appearance-customizations", "ThemeDesignerIndex")]
    public async Task<IActionResult> Index(
        string search,
        ThemeDesignItemType? type,
        ThemeDesignItemShow show,
        PagerParameters pagerParameters,
        [FromServices] IOptions<PagerOptions> pagerOptions,
        [FromServices] IShapeFactory shapeFactory)
    {
        if (!await _overview.CanDesignAsync())
        {
            return Forbid();
        }

        var items = await _overview.ListAsync(search, type, show);
        var pager = new Pager(pagerParameters, pagerOptions.Value);
        var routeData = new RouteData();

        if (!string.IsNullOrWhiteSpace(search))
        {
            routeData.Values.TryAdd(nameof(search), search);
        }

        if (type is not null)
        {
            routeData.Values.TryAdd(nameof(type), type.ToString());
        }

        if (show != ThemeDesignItemShow.All)
        {
            routeData.Values.TryAdd(nameof(show), show.ToString());
        }

        return View(new ThemeDesignerIndexViewModel
        {
            Search = search,
            Type = type,
            Show = show,
            Draft = await _draftService.GetDraftAsync(),
            Themes = await _shapeExplorer.GetActiveThemesAsync(),
            AddableKinds = await _overview.GetAddableKindsAsync(),
            List = new AdminListContext<ThemeDesignItem>
            {
                Source = items.Skip(pager.GetStartIndex()).Take(pager.PageSize).ToArray(),
                Pager = await shapeFactory.PagerAsync(pager, items.Count, routeData),
                ToolbarActions = await shapeFactory.CreateAsync("ThemeDesignerListFilters", Arguments.From(new { Type = type, Show = show })),
                BulkActions =
                [
                    new SelectListItem(S["Publish"], nameof(ThemeDesignBulkAction.Publish)),
                    new SelectListItem(S["Remove"], nameof(ThemeDesignBulkAction.Remove)),
                    new SelectListItem(S["Drop from draft"], nameof(ThemeDesignBulkAction.Drop)),
                ],
            },
        });
    }

    [HttpPost]
    [ActionName(nameof(Index))]
    [FormValueRequired("submit.BulkAction")]
    [Admin("appearance-customizations", "ThemeDesignerIndex")]
    public async Task<IActionResult> IndexBulkPost(ThemeDesignBulkAction bulkAction, string[] itemIds)
    {
        if (!await _overview.CanDesignAsync())
        {
            return Forbid();
        }

        var chosen = new List<(ThemeDesignChangeKind Kind, string Name)>();

        foreach (var key in itemIds?.Distinct(StringComparer.OrdinalIgnoreCase) ?? [])
        {
            if (ThemeDesignChange.TryParseKey(key, out var kind, out var name))
            {
                chosen.Add((kind, name));
            }
        }

        if (bulkAction == ThemeDesignBulkAction.Publish)
        {
            var draftKeys = (await _draftService.GetChangesAsync()).Select(change => change.Key).ToHashSet(StringComparer.OrdinalIgnoreCase);
            var keys = chosen.Select(item => ThemeDesignChange.GetKey(item.Kind, item.Name)).Where(draftKeys.Contains).ToArray();

            if (keys.Length > 0)
            {
                return RedirectToAction(nameof(Publish), new { keys });
            }

            await _notifier.WarningAsync(H["Your draft has no change to any of them, so there is nothing to publish."]);

            return RedirectToAction(nameof(Index));
        }

        var changed = 0;

        // Templates first: a stylesheet or script can only go once no template asks for it.
        foreach (var (kind, name) in chosen.OrderBy(item => item.Kind == ThemeDesignChangeKind.SiteResource))
        {
            var result = bulkAction switch
            {
                ThemeDesignBulkAction.Remove => await RemoveInDraftAsync(kind, name),
                ThemeDesignBulkAction.Drop when await IsInDraftAsync(kind, name) => await _draftService.RevertAsync(kind, name),
                _ => null,
            };

            if (result is null)
            {
                continue;
            }

            if (result.Succeeded)
            {
                changed++;

                continue;
            }

            await NotifyErrorsAsync(result);
        }

        if (changed > 0)
        {
            await _notifier.SuccessAsync(bulkAction == ThemeDesignBulkAction.Remove
                ? H.Plural(changed, "1 item is removed in your draft. What is live stays until you publish.", "{0} items are removed in your draft. What is live stays until you publish.")
                : H.Plural(changed, "1 change has been dropped from your draft.", "{0} changes have been dropped from your draft."));
        }

        return RedirectToAction(nameof(Index));
    }

    [Admin("appearance-customizations/files", "ThemeDesignerFiles")]
    public async Task<IActionResult> Files(
        ThemeDesignChangeKind? kind,
        string place,
        string search,
        ThemeFileTemplateShow show,
        PagerParameters pagerParameters,
        [FromServices] IOptions<PagerOptions> pagerOptions,
        [FromServices] IShapeFactory shapeFactory)
    {
        var kinds = (await _overview.GetAddableKindsAsync()).Where(candidate => candidate != ThemeDesignChangeKind.SiteResource).ToArray();

        if (kinds.Length == 0 || (kind is not null && !kinds.Contains(kind.Value)))
        {
            return Forbid();
        }

        kind ??= kinds[0];

        // The themes of the front end and of the admin differ, so the place may not go with the kind that was chosen.
        var places = await _fileTemplates.ListPlacesAsync(kind.Value);
        var chosen = places.FirstOrDefault(candidate => string.Equals(candidate.Value, place, StringComparison.OrdinalIgnoreCase));
        place = (chosen ?? (places.Count > 0 ? places[0] : null))?.Value;

        var files = await _fileTemplates.ListAsync(kind.Value, place, search, show);
        var pager = new Pager(pagerParameters, pagerOptions.Value);
        var routeData = new RouteData();

        routeData.Values.TryAdd(nameof(kind), kind.ToString());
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
            Search = search,
            List = new AdminListContext<ThemeFileTemplate>
            {
                Source = files.Skip(pager.GetStartIndex()).Take(pager.PageSize).ToArray(),
                Pager = await shapeFactory.PagerAsync(pager, files.Count, routeData),
                ToolbarActions = await shapeFactory.CreateAsync("ThemeFileTemplatesFilters", Arguments.From(new { Kinds = kinds, Kind = kind.Value, Places = places, Place = place, Show = show })),
            },
        });
    }

    [Admin("appearance-customizations/files/view", "ThemeDesignerViewFile")]
    public async Task<IActionResult> ViewFile(ThemeDesignChangeKind kind, string place, string name)
    {
        if (!await CanAddAsync(kind))
        {
            return Forbid();
        }

        var file = await _fileTemplates.FindAsync(kind, place, name);

        if (file is null)
        {
            return NotFound();
        }

        var template = await _draftService.GetTemplateAsync(GetScope(kind), file.Name);

        return View(new ThemeFileTemplateViewModel
        {
            File = file,
            Live = ToSource(template?.PublishedContent),
        });
    }

    [Admin("appearance-customizations/create", "ThemeDesignerCreate")]
    public async Task<IActionResult> Create(ThemeDesignItemType type, string place, string file)
    {
        var kind = GetKind(type);

        if (!await CanAddAsync(kind))
        {
            return Forbid();
        }

        var viewModel = new ThemeDesignEditViewModel
        {
            Type = type,
            Kind = kind,
            IsNew = true,
        };

        if (kind == ThemeDesignChangeKind.SiteResource)
        {
            viewModel.Editor = await _resourceDisplayManager.BuildEditorAsync(NewResource(type), _updateModelAccessor.ModelUpdater, isNew: true);

            return View(nameof(Edit), viewModel);
        }

        var template = new ThemeTemplateEditViewModel { Kind = kind, IsNew = true };

        viewModel.File = await _fileTemplates.FindAsync(kind, place, file);

        if (viewModel.File is { } source)
        {
            // Another template can start from the file when its own name is taken.
            template.Name = source.IsLive || source.IsInDraft ? null : source.Name;
            template.Description = GetFileDescription(source);
            template.Content = source.IsLiquid ? source.Content : null;
        }

        viewModel.Editor = await _templateDisplayManager.BuildEditorAsync(template, _updateModelAccessor.ModelUpdater, isNew: true);

        return View(nameof(Edit), viewModel);
    }

    [HttpPost]
    [ActionName(nameof(Create))]
    [Admin("appearance-customizations/create", "ThemeDesignerCreate")]
    public async Task<IActionResult> CreatePost(ThemeDesignItemType type, [FromQuery] string place, [FromQuery] string file, [FromForm(Name = "submit")] string submit)
    {
        var kind = GetKind(type);

        if (!await CanAddAsync(kind))
        {
            return Forbid();
        }

        var viewModel = new ThemeDesignEditViewModel
        {
            Type = type,
            Kind = kind,
            IsNew = true,
        };

        if (kind == ThemeDesignChangeKind.SiteResource)
        {
            var resource = NewResource(type);

            viewModel.Editor = await _resourceDisplayManager.UpdateEditorAsync(resource, _updateModelAccessor.ModelUpdater, isNew: true);
            await CatalogEntryValidation.ValidateAsync(_resourceManager, resource, _updateModelAccessor.ModelUpdater, nameof(SiteResource), HttpContext.RequestAborted);

            if (ModelState.IsValid && await _draftService.GetResourceAsync(resource.Name) is not null)
            {
                ModelState.AddModelError(string.Empty, S["There is a stylesheet or script named '{0}' already. Edit that one, or choose another name.", resource.Name]);
            }

            return await SaveResourceAsync(viewModel, resource, submit);
        }

        var template = new ThemeTemplateEditViewModel { Kind = kind, IsNew = true };

        viewModel.File = await _fileTemplates.FindAsync(kind, place, file);
        viewModel.Editor = await _templateDisplayManager.UpdateEditorAsync(template, _updateModelAccessor.ModelUpdater, isNew: true);
        template.Name = template.Name?.Trim();

        if (ModelState.IsValid && await _draftService.GetTemplateAsync(GetScope(kind), template.Name) is not null)
        {
            ModelState.AddModelError(string.Empty, S["There is a template named '{0}' already. Edit that one.", template.Name]);
        }

        return await SaveTemplateAsync(viewModel, template, submit);
    }

    [Admin("appearance-customizations/edit", "ThemeDesignerEdit")]
    public async Task<IActionResult> Edit(ThemeDesignChangeKind kind, string name, string place, string file)
    {
        if (!await _overview.CanDesignAsync())
        {
            return Forbid();
        }

        if (kind == ThemeDesignChangeKind.SiteResource)
        {
            var resource = await GetResourceToEditAsync(name);

            return resource is null ? NotFound() : View(new ThemeDesignEditViewModel
            {
                Type = GetType(resource),
                Kind = kind,
                Name = resource.Name,
                Editor = await _resourceDisplayManager.BuildEditorAsync(resource, _updateModelAccessor.ModelUpdater, isNew: false),
            });
        }

        var template = await GetTemplateToEditAsync(kind, name);

        if (template is null)
        {
            return NotFound();
        }

        var source = await _fileTemplates.FindAsync(kind, place, file);

        if (source is { IsLiquid: true, Content: not null })
        {
            template.Content = source.Content;
        }

        return View(new ThemeDesignEditViewModel
        {
            Type = GetType(kind),
            Kind = kind,
            Name = template.Name,
            File = source,
            Editor = await _templateDisplayManager.BuildEditorAsync(template, _updateModelAccessor.ModelUpdater, isNew: false),
        });
    }

    [HttpPost]
    [ActionName(nameof(Edit))]
    [Admin("appearance-customizations/edit", "ThemeDesignerEdit")]
    public async Task<IActionResult> EditPost(
        [FromQuery] ThemeDesignChangeKind kind,
        [FromQuery] string name,
        [FromQuery] string place,
        [FromQuery] string file,
        [FromForm(Name = "submit")] string submit)
    {
        if (!await _overview.CanDesignAsync())
        {
            return Forbid();
        }

        var viewModel = new ThemeDesignEditViewModel { Kind = kind };

        if (kind == ThemeDesignChangeKind.SiteResource)
        {
            var resource = await GetResourceToEditAsync(name);

            if (resource is null)
            {
                return NotFound();
            }

            viewModel.Name = resource.Name;
            viewModel.Editor = await _resourceDisplayManager.UpdateEditorAsync(resource, _updateModelAccessor.ModelUpdater, isNew: false);
            viewModel.Type = GetType(resource);
            await CatalogEntryValidation.ValidateAsync(_resourceManager, resource, _updateModelAccessor.ModelUpdater, nameof(SiteResource), HttpContext.RequestAborted);

            if (!string.Equals(resource.Name, viewModel.Name, StringComparison.OrdinalIgnoreCase))
            {
                ModelState.AddModelError(string.Empty, S["The name '{0}' can't change, because templates ask for it by name. To use another name, add a new one and remove this one.", viewModel.Name]);
            }

            return await SaveResourceAsync(viewModel, resource, submit);
        }

        var template = await GetTemplateToEditAsync(kind, name);

        if (template is null)
        {
            return NotFound();
        }

        viewModel.Name = template.Name;
        viewModel.Type = GetType(kind);
        viewModel.File = await _fileTemplates.FindAsync(kind, place, file);
        viewModel.Editor = await _templateDisplayManager.UpdateEditorAsync(template, _updateModelAccessor.ModelUpdater, isNew: false);
        template.Name = template.Name?.Trim();

        // Names don't tell upper from lower case, so another case isn't another name.
        if (string.Equals(template.Name, viewModel.Name, StringComparison.OrdinalIgnoreCase))
        {
            template.Name = viewModel.Name;
        }

        return await SaveTemplateAsync(viewModel, template, submit);
    }

    [Admin("appearance-customizations/compare", "ThemeDesignerCompare")]
    public async Task<IActionResult> Compare(ThemeDesignChangeKind kind, string name)
    {
        if (!await _overview.CanDesignAsync())
        {
            return Forbid();
        }

        var model = new ThemeDesignCompareViewModel { Kind = kind };

        if (kind == ThemeDesignChangeKind.SiteResource)
        {
            var details = await _draftService.GetResourceAsync(name);

            if (details is null)
            {
                return NotFound();
            }

            model.Name = details.Draft?.Name ?? details.Published?.Name ?? name;
            model.Status = details.DraftStatus;
            model.Live = ToSource(details.Published);
            model.Draft = ToSource(details.Draft);
        }
        else
        {
            var details = await _draftService.GetTemplateAsync(GetScope(kind), name);

            if (details is null)
            {
                return NotFound();
            }

            model.Name = details.Name;
            model.Status = details.DraftStatus;
            model.Live = ToSource(details.PublishedContent);
            model.Draft = ToSource(details.DraftContent);
        }

        return View(model);
    }

    [HttpPost]
    [Admin("appearance-customizations/remove", "ThemeDesignerRemove")]
    public async Task<IActionResult> Remove(ThemeDesignChangeKind kind, string name)
    {
        if (!await _overview.CanDesignAsync())
        {
            return Forbid();
        }

        var result = await RemoveInDraftAsync(kind, name);

        await NotifyAsync(result, H["'{0}' is removed in your draft. It stays live until you publish.", name]);

        return RedirectToAction(nameof(Index));
    }

    [HttpPost]
    [Admin("appearance-customizations/revert", "ThemeDesignerRevert")]
    public async Task<IActionResult> Revert(ThemeDesignChangeKind kind, string name)
    {
        if (!await _overview.CanDesignAsync())
        {
            return Forbid();
        }

        var result = await _draftService.RevertAsync(kind, name);

        await NotifyAsync(result, H["The change has been dropped from your draft."]);

        return RedirectToAction(nameof(Index));
    }

    [Admin("appearance-customizations/publish", "ThemeDesignerPublish")]
    public async Task<IActionResult> Publish(string[] keys)
    {
        if (!await _overview.CanDesignAsync())
        {
            return Forbid();
        }

        return View(new ThemeDesignPublishViewModel
        {
            Keys = keys ?? [],
            Plan = await _publisher.GetPlanAsync(GetSelection(keys)),
        });
    }

    [HttpPost]
    [ActionName(nameof(Publish))]
    [Admin("appearance-customizations/publish", "ThemeDesignerPublish")]
    public async Task<IActionResult> PublishPost(string[] keys, string token)
    {
        if (!await _overview.CanDesignAsync())
        {
            return Forbid();
        }

        var result = await _publisher.PublishAsync(GetSelection(keys), token);

        await NotifyAsync(result, H["Published. Everyone sees it now, and what it replaced is in the history."]);

        return result.Succeeded
            ? RedirectToAction(nameof(Index))
            : RedirectToAction(nameof(Publish), new { keys });
    }

    [Admin("appearance-customizations/history", "ThemeDesignerHistory")]
    public async Task<IActionResult> History(
        ThemeDesignChangeKind kind,
        string name,
        PagerParameters pagerParameters,
        [FromServices] IOptions<PagerOptions> pagerOptions,
        [FromServices] IShapeFactory shapeFactory)
    {
        if (string.IsNullOrWhiteSpace(name))
        {
            return NotFound();
        }

        var pager = new Pager(pagerParameters, pagerOptions.Value);
        var page = await _history.ListAsync(kind, name, pager.GetStartIndex(), pager.PageSize);

        if (page is null)
        {
            return Forbid();
        }

        var routeData = new RouteData();

        routeData.Values.TryAdd(nameof(kind), kind.ToString());
        routeData.Values.TryAdd(nameof(name), name);

        return View(new ThemeDesignHistoryViewModel
        {
            Kind = kind,
            Name = name,
            Page = page,
            InDraft = await IsInDraftAsync(kind, name),
            List = new AdminListContext<ThemeDesignVersionSummary>
            {
                Source = page.Versions,
                Pager = await shapeFactory.PagerAsync(pager, page.TotalCount, routeData),
            },
        });
    }

    [Admin("appearance-customizations/history/version", "ThemeDesignerVersion")]
    public async Task<IActionResult> Version(string id)
    {
        if (!await _overview.CanDesignAsync())
        {
            return Forbid();
        }

        var version = await _history.GetAsync(id);

        if (version is null)
        {
            return NotFound();
        }

        var model = new ThemeDesignVersionViewModel { Version = version };

        if (version.Kind == ThemeDesignChangeKind.SiteResource)
        {
            model.Source = version.Removed ? null : ToSource(version.Resource);
            model.Live = ToSource((await _draftService.GetResourceAsync(version.Name))?.Published);
        }
        else
        {
            model.Source = version.Removed ? null : ToSource(version.Content);
            model.Live = ToSource((await _draftService.GetTemplateAsync(GetScope(version.Kind), version.Name))?.PublishedContent);
        }

        return View(model);
    }

    [HttpPost]
    [Admin("appearance-customizations/history/restore", "ThemeDesignerRestore")]
    public async Task<IActionResult> Restore(string id)
    {
        if (!await _overview.CanDesignAsync())
        {
            return Forbid();
        }

        var version = await _history.GetAsync(id);

        if (version is null)
        {
            return NotFound();
        }

        var result = await _history.RestoreAsync(id);

        await NotifyAsync(result, version.Removed
            ? H["'{0}' is no longer live, as it was then. What was live is in the history.", version.Name]
            : H["The earlier version of '{0}' is live again. What it replaced is in the history.", version.Name]);

        return RedirectToAction(nameof(History), new { kind = version.Kind, name = version.Name });
    }

    [HttpPost]
    [Admin("appearance-customizations/history/remove", "ThemeDesignerRemoveLive")]
    public async Task<IActionResult> RemoveLive(ThemeDesignChangeKind kind, string name)
    {
        if (!await _overview.CanDesignAsync())
        {
            return Forbid();
        }

        var result = await _history.RemoveAsync(kind, name);

        await NotifyAsync(result, kind == ThemeDesignChangeKind.SiteResource
            ? H["'{0}' is no longer live. What it was is in the history.", name]
            : H["'{0}' is no longer live, so the theme's own file is used again. What it was is in the history.", name]);

        return RedirectToAction(nameof(History), new { kind, name });
    }

    [HttpPost]
    [Admin("appearance-customizations/discard", "ThemeDesignerDiscard")]
    public async Task<IActionResult> Discard()
    {
        if (!await _overview.CanDesignAsync())
        {
            return Forbid();
        }

        var result = await _draftService.DiscardAsync();

        await NotifyAsync(result, H["Your draft has been discarded."]);

        return RedirectToAction(nameof(Index));
    }

    [HttpPost]
    [Admin("appearance-customizations/preview", "ThemeDesignerPreview")]
    public async Task<IActionResult> Preview(bool preview, string returnUrl)
    {
        if (!await _overview.CanDesignAsync())
        {
            return Forbid();
        }

        var result = await _draftService.SetPreviewAsync(preview);

        await NotifyAsync(result, preview
            ? H["You see your draft while you browse the site."]
            : H["You see the published site while you browse. Your draft is kept."]);

        return !string.IsNullOrEmpty(returnUrl) && Url.IsLocalUrl(returnUrl)
            ? LocalRedirect(returnUrl)
            : RedirectToAction(nameof(Index));
    }

    private async Task<IActionResult> SaveTemplateAsync(ThemeDesignEditViewModel viewModel, ThemeTemplateEditViewModel template, string submit)
    {
        var scope = GetScope(viewModel.Kind);

        if (ModelState.IsValid)
        {
            AddErrors(viewModel.Name is not null && !string.Equals(viewModel.Name, template.Name, StringComparison.Ordinal)
                ? await _draftService.RenameTemplateAsync(scope, viewModel.Name, template.Name, template.Content, template.Description)
                : await _draftService.SaveTemplateAsync(scope, template.Name, template.Content, template.Description, GetOrigin(viewModel.File, template.Name)));
        }

        if (!ModelState.IsValid)
        {
            return View(nameof(Edit), viewModel);
        }

        // Leaving the theme's own stylesheets and scripts out can be what the designer wants, so it is only pointed out.
        if (template.Name.StartsWith("Layout", StringComparison.OrdinalIgnoreCase) &&
            await _shapeExplorer.GetShapeSourceAsync(scope, "Layout") is { Content: not null } themeLayout &&
            ThemeResourceTags.GetDropped(themeLayout.Content, template.Content) is { Count: > 0 } dropped)
        {
            await _notifier.WarningAsync(H["The theme's own layout loads {0}, and this one doesn't. Menus, pagers and content may lose their styling. Preview the site before you publish.", string.Join(", ", dropped)]);
        }

        return await SavedAsync(viewModel.Kind, template.Name, submit);
    }

    private async Task<IActionResult> SaveResourceAsync(ThemeDesignEditViewModel viewModel, SiteResource resource, string submit)
    {
        if (ModelState.IsValid)
        {
            AddErrors(await _draftService.SaveResourceAsync(resource));
        }

        return ModelState.IsValid
            ? await SavedAsync(viewModel.Kind, resource.Name, submit)
            : View(nameof(Edit), viewModel);
    }

    private async Task<IActionResult> SavedAsync(ThemeDesignChangeKind kind, string name, string submit)
    {
        await _notifier.SuccessAsync(H["'{0}' is saved in your draft. Only you see it until you publish.", name]);

        return submit == SaveAndContinue
            ? RedirectToAction(nameof(Edit), new { kind, name })
            : RedirectToAction(nameof(Index));
    }

    private void AddErrors(ThemeDesignResult result)
    {
        foreach (var error in result.Errors)
        {
            ModelState.AddModelError(string.Empty, error);
        }
    }

    // The draft's version when there is one. A template the draft removes starts from the live one again.
    private async Task<ThemeTemplateEditViewModel> GetTemplateToEditAsync(ThemeDesignChangeKind kind, string name)
    {
        var details = await _draftService.GetTemplateAsync(GetScope(kind), name);

        return details is null ? null : new ThemeTemplateEditViewModel
        {
            Kind = kind,
            Name = details.Name,
            Description = details.DraftContent is null ? details.PublishedDescription : details.DraftDescription,
            Content = details.DraftContent ?? details.PublishedContent,
        };
    }

    private async Task<SiteResource> GetResourceToEditAsync(string name)
    {
        var details = await _draftService.GetResourceAsync(name);
        var resource = details?.Draft ?? details?.Published;

        if (details?.Draft is not null)
        {
            // The editor shows the address of a resource with a version, and the draft's copy isn't served there.
            resource.Version = null;
        }

        return resource;
    }

    private async Task<bool> IsInDraftAsync(ThemeDesignChangeKind kind, string name)
    {
        var draft = await _draftService.GetDraftAsync();

        return kind == ThemeDesignChangeKind.SiteResource
            ? draft?.FindResource(name) is not null
            : draft?.FindTemplate(GetScope(kind), name) is not null;
    }

    private Task<ThemeDesignResult> RemoveInDraftAsync(ThemeDesignChangeKind kind, string name)
        => kind == ThemeDesignChangeKind.SiteResource
            ? _draftService.RemoveResourceAsync(name)
            : _draftService.RemoveTemplateAsync(GetScope(kind), name);

    private string GetFileDescription(ThemeFileTemplate file)
        => file.IsLiquid ? S["Started from {0} ({1})", file.ExtensionName, file.RelativePath].Value : null;

    // A template by another name doesn't replace the file, so it isn't compared with it later.
    private static ThemeTemplateFile GetOrigin(ThemeFileTemplate file, string name)
        => string.Equals(file?.Name, name, StringComparison.OrdinalIgnoreCase) ? file.Origin : null;

    private async Task<bool> CanAddAsync(ThemeDesignChangeKind kind)
        => (await _overview.GetAddableKindsAsync()).Contains(kind);

    private static ThemeDesignSourceViewModel ToSource(string text)
        => text is null ? null : new ThemeDesignSourceViewModel { Text = text };

    private ThemeDesignSourceViewModel ToSource(SiteResource resource)
        => resource is null ? null : new ThemeDesignSourceViewModel
        {
            Text = resource.Content,
            Settings =
            [
                new(S["Type"], resource.Type == SiteResourceType.Script ? S["Script"] : S["Stylesheet"]),
                new(S["Enabled"], resource.Enabled ? S["Yes"] : S["No"]),
                new(S["Pages"], resource.Target switch
                {
                    SiteResourceTarget.Admin => S["The admin"],
                    SiteResourceTarget.Everywhere => S["Both"],
                    _ => S["The front end"],
                }),
                new(S["Themes"], resource.Themes is { Count: > 0 } ? string.Join(", ", resource.Themes) : S["Every theme"]),
                new(S["Added to"], resource.Placement == SiteResourcePlacement.OnDemand ? S["Only pages whose templates ask for it by name"] : S["Every page"]),
                new(S["Location"], resource.Location == SiteResourceLocation.Head || resource.Type == SiteResourceType.Stylesheet ? S["In the head"] : S["At the end of the page"]),
                new(S["Depends on"], resource.Dependencies is { Count: > 0 } ? string.Join(", ", resource.Dependencies) : S["Nothing"]),
                new(S["Order"], resource.Position.ToString()),
                new(S["Minify"], resource.Minify ? S["Yes"] : S["No"]),
            ],
        };

    private static string[] GetSelection(string[] keys)
        => keys is { Length: > 0 } ? keys : null;

    private static SiteResource NewResource(ThemeDesignItemType type)
        => new() { Type = type == ThemeDesignItemType.Script ? SiteResourceType.Script : SiteResourceType.Stylesheet };

    private static ThemeDesignScope GetScope(ThemeDesignChangeKind kind)
        => kind == ThemeDesignChangeKind.AdminTemplate ? ThemeDesignScope.Admin : ThemeDesignScope.Site;

    private static ThemeDesignChangeKind GetKind(ThemeDesignItemType type)
        => type switch
        {
            ThemeDesignItemType.AdminTemplate => ThemeDesignChangeKind.AdminTemplate,
            ThemeDesignItemType.Stylesheet or ThemeDesignItemType.Script => ThemeDesignChangeKind.SiteResource,
            _ => ThemeDesignChangeKind.SiteTemplate,
        };

    private static ThemeDesignItemType GetType(ThemeDesignChangeKind kind)
        => kind == ThemeDesignChangeKind.AdminTemplate ? ThemeDesignItemType.AdminTemplate : ThemeDesignItemType.SiteTemplate;

    private static ThemeDesignItemType GetType(SiteResource resource)
        => resource.Type == SiteResourceType.Script ? ThemeDesignItemType.Script : ThemeDesignItemType.Stylesheet;

    private async Task NotifyAsync(ThemeDesignResult result, LocalizedHtmlString success)
    {
        if (result.Succeeded)
        {
            await _notifier.SuccessAsync(success);

            return;
        }

        await NotifyErrorsAsync(result);
    }

    private async Task NotifyErrorsAsync(ThemeDesignResult result)
    {
        foreach (var error in result.Errors)
        {
            await _notifier.ErrorAsync(H["{0}", error]);
        }
    }
}
