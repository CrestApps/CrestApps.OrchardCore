using CrestApps.Core.Services;
using CrestApps.OrchardCore.Core.Validation;
using CrestApps.OrchardCore.SiteResources.Models;
using CrestApps.OrchardCore.ThemeDesigner.Models;
using CrestApps.OrchardCore.ThemeDesigner.Services;
using CrestApps.OrchardCore.ThemeDesigner.ViewModels;
using Microsoft.AspNetCore.Mvc;
using Microsoft.AspNetCore.Mvc.Localization;
using Microsoft.AspNetCore.Routing;
using Microsoft.Extensions.Localization;
using Microsoft.Extensions.Options;
using OrchardCore.Admin;
using OrchardCore.DisplayManagement;
using OrchardCore.DisplayManagement.ModelBinding;
using OrchardCore.DisplayManagement.Notify;
using OrchardCore.Navigation;

namespace CrestApps.OrchardCore.ThemeDesigner.Controllers;

/// <summary>
/// Design › Appearance customizations: every live template and site resource with the signed-in designer's draft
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
            },
        });
    }

    [Admin("appearance-customizations/create", "ThemeDesignerCreate")]
    public async Task<IActionResult> Create(ThemeDesignItemType type)
    {
        if (!await CanAddAsync(GetKind(type)))
        {
            return Forbid();
        }

        return View(nameof(Edit), new ThemeDesignEditViewModel
        {
            Type = type,
            Kind = GetKind(type),
            IsNew = true,
            Editor = GetKind(type) == ThemeDesignChangeKind.SiteResource
                ? await _resourceDisplayManager.BuildEditorAsync(NewResource(type), _updateModelAccessor.ModelUpdater, isNew: true)
                : await _templateDisplayManager.BuildEditorAsync(new ThemeTemplateEditViewModel { Kind = GetKind(type), IsNew = true }, _updateModelAccessor.ModelUpdater, isNew: true),
        });
    }

    [HttpPost]
    [ActionName(nameof(Create))]
    [Admin("appearance-customizations/create", "ThemeDesignerCreate")]
    public async Task<IActionResult> CreatePost(ThemeDesignItemType type, [FromForm(Name = "submit")] string submit)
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

        viewModel.Editor = await _templateDisplayManager.UpdateEditorAsync(template, _updateModelAccessor.ModelUpdater, isNew: true);
        template.Name = template.Name?.Trim();

        if (ModelState.IsValid && await _draftService.GetTemplateAsync(GetScope(kind), template.Name) is not null)
        {
            ModelState.AddModelError(string.Empty, S["There is a template named '{0}' already. Edit that one.", template.Name]);
        }

        return await SaveTemplateAsync(viewModel, template, submit);
    }

    [Admin("appearance-customizations/edit", "ThemeDesignerEdit")]
    public async Task<IActionResult> Edit(ThemeDesignChangeKind kind, string name)
    {
        if (!await _overview.CanDesignAsync())
        {
            return Forbid();
        }

        if (kind == ThemeDesignChangeKind.SiteResource)
        {
            var (resource, resourceVersion) = await GetResourceToEditAsync(name);

            return resource is null ? NotFound() : View(new ThemeDesignEditViewModel
            {
                Type = GetType(resource),
                Kind = kind,
                Name = resource.Name,
                Version = resourceVersion,
                Editor = await _resourceDisplayManager.BuildEditorAsync(resource, _updateModelAccessor.ModelUpdater, isNew: false),
            });
        }

        var (template, templateVersion) = await GetTemplateToEditAsync(kind, name);

        return template is null ? NotFound() : View(new ThemeDesignEditViewModel
        {
            Type = GetType(kind),
            Kind = kind,
            Name = template.Name,
            Version = templateVersion,
            Editor = await _templateDisplayManager.BuildEditorAsync(template, _updateModelAccessor.ModelUpdater, isNew: false),
        });
    }

    [HttpPost]
    [ActionName(nameof(Edit))]
    [Admin("appearance-customizations/edit", "ThemeDesignerEdit")]
    public async Task<IActionResult> EditPost([FromQuery] ThemeDesignChangeKind kind, [FromQuery] string name, [FromForm] string version, [FromForm(Name = "submit")] string submit)
    {
        if (!await _overview.CanDesignAsync())
        {
            return Forbid();
        }

        var viewModel = new ThemeDesignEditViewModel { Kind = kind };

        if (kind == ThemeDesignChangeKind.SiteResource)
        {
            var (resource, resourceVersion) = await GetResourceToEditAsync(name);

            if (resource is null)
            {
                return NotFound();
            }

            viewModel.Name = resource.Name;
            CheckVersion(viewModel, version, resourceVersion);
            viewModel.Editor = await _resourceDisplayManager.UpdateEditorAsync(resource, _updateModelAccessor.ModelUpdater, isNew: false);
            viewModel.Type = GetType(resource);
            await CatalogEntryValidation.ValidateAsync(_resourceManager, resource, _updateModelAccessor.ModelUpdater, nameof(SiteResource), HttpContext.RequestAborted);

            if (!string.Equals(resource.Name, viewModel.Name, StringComparison.OrdinalIgnoreCase))
            {
                ModelState.AddModelError(string.Empty, S["The name '{0}' can't change, because templates ask for it by name. To use another name, add a new one and remove this one.", viewModel.Name]);
            }

            return await SaveResourceAsync(viewModel, resource, submit);
        }

        var (template, templateVersion) = await GetTemplateToEditAsync(kind, name);

        if (template is null)
        {
            return NotFound();
        }

        viewModel.Name = template.Name;
        CheckVersion(viewModel, version, templateVersion);
        viewModel.Type = GetType(kind);
        viewModel.Editor = await _templateDisplayManager.UpdateEditorAsync(template, _updateModelAccessor.ModelUpdater, isNew: false);

        // The name is shown read-only; whatever is posted, the template that was opened is the one saved.
        template.Name = viewModel.Name;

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

        var result = kind == ThemeDesignChangeKind.SiteResource
            ? await _draftService.RemoveResourceAsync(name)
            : await _draftService.RemoveTemplateAsync(GetScope(kind), name);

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
            AddErrors(await _draftService.SaveTemplateAsync(scope, template.Name, template.Content, template.Description));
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

    // Someone else may have published the item, or the AI changed it in the draft, while the page was open. The page shows
    // what was typed again with the current version, so saving a second time is a choice.
    private void CheckVersion(ThemeDesignEditViewModel viewModel, string opened, string current)
    {
        viewModel.Version = current;

        if (!string.Equals(opened, current, StringComparison.Ordinal))
        {
            ModelState.AddModelError(string.Empty, S["'{0}' was changed on the site or in your draft after you opened this page. Open it in another tab to see the newer version. To replace that version with what you have here, save again.", viewModel.Name]);
        }
    }

    private void AddErrors(ThemeDesignResult result)
    {
        foreach (var error in result.Errors)
        {
            ModelState.AddModelError(string.Empty, error);
        }
    }

    // The draft's version when there is one. A template the draft removes starts from the live one again.
    private async Task<(ThemeTemplateEditViewModel Template, string Version)> GetTemplateToEditAsync(ThemeDesignChangeKind kind, string name)
    {
        var details = await _draftService.GetTemplateAsync(GetScope(kind), name);

        if (details is null)
        {
            return default;
        }

        var template = new ThemeTemplateEditViewModel
        {
            Kind = kind,
            Name = details.Name,
            Description = details.DraftContent is null ? details.PublishedDescription : details.DraftDescription,
            Content = details.DraftContent ?? details.PublishedContent,
        };

        return (template, details.Version);
    }

    private async Task<(SiteResource Resource, string Version)> GetResourceToEditAsync(string name)
    {
        var details = await _draftService.GetResourceAsync(name);
        var resource = details?.Draft ?? details?.Published;

        if (details?.Draft is not null)
        {
            // The editor shows the address of a resource with a version, and the draft's copy isn't served there.
            resource.Version = null;
        }

        return (resource, details?.Version);
    }

    private async Task<bool> IsInDraftAsync(ThemeDesignChangeKind kind, string name)
    {
        var draft = await _draftService.GetDraftAsync();

        return kind == ThemeDesignChangeKind.SiteResource
            ? draft?.FindResource(name) is not null
            : draft?.FindTemplate(GetScope(kind), name) is not null;
    }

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

        foreach (var error in result.Errors)
        {
            await _notifier.ErrorAsync(H["{0}", error]);
        }
    }
}
