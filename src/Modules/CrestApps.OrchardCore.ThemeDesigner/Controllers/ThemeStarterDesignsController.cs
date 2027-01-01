using CrestApps.OrchardCore.ThemeDesigner.Models;
using CrestApps.OrchardCore.ThemeDesigner.Services;
using CrestApps.OrchardCore.ThemeDesigner.StarterDesigns;
using CrestApps.OrchardCore.ThemeDesigner.ViewModels;
using Microsoft.AspNetCore.Mvc;
using Microsoft.AspNetCore.Mvc.Localization;
using Microsoft.Extensions.Localization;
using OrchardCore.Admin;
using OrchardCore.DisplayManagement;
using OrchardCore.DisplayManagement.ModelBinding;
using OrchardCore.DisplayManagement.Notify;

namespace CrestApps.OrchardCore.ThemeDesigner.Controllers;

/// <summary>
/// Adds a profile from a starter design, or applies one to a profile. Nothing here changes what visitors see.
/// </summary>
[Admin]
public sealed class ThemeStarterDesignsController : Controller
{
    private readonly IThemeStarterDesignManager _designManager;
    private readonly IThemeProfileManager _profileManager;
    private readonly IDisplayManager<ThemeStarterDesignViewModel> _displayManager;
    private readonly IUpdateModelAccessor _updateModelAccessor;
    private readonly INotifier _notifier;

    internal readonly IHtmlLocalizer H;
    internal readonly IStringLocalizer S;

    public ThemeStarterDesignsController(
        IThemeStarterDesignManager designManager,
        IThemeProfileManager profileManager,
        IDisplayManager<ThemeStarterDesignViewModel> displayManager,
        IUpdateModelAccessor updateModelAccessor,
        INotifier notifier,
        IHtmlLocalizer<ThemeStarterDesignsController> htmlLocalizer,
        IStringLocalizer<ThemeStarterDesignsController> stringLocalizer)
    {
        _designManager = designManager;
        _profileManager = profileManager;
        _displayManager = displayManager;
        _updateModelAccessor = updateModelAccessor;
        _notifier = notifier;
        H = htmlLocalizer;
        S = stringLocalizer;
    }

    [Admin("appearance-and-styling/add-profile/{designName}", "ThemeStarterDesignCreate")]
    public Task<IActionResult> Create(string designName)
        => ShowAsync(designName, null);

    [HttpPost]
    [ActionName(nameof(Create))]
    [Admin("appearance-and-styling/add-profile/{designName}", "ThemeStarterDesignCreate")]
    public Task<IActionResult> CreatePost(string designName, ThemeStarterDesignViewModel model)
        => SaveAsync(designName, null, model);

    [Admin("appearance-and-styling/{profileId:length(26)}/starter-design/{designName}", "ThemeStarterDesignApply")]
    public Task<IActionResult> Apply(string profileId, string designName)
        => ShowAsync(designName, profileId);

    [HttpPost]
    [ActionName(nameof(Apply))]
    [Admin("appearance-and-styling/{profileId:length(26)}/starter-design/{designName}", "ThemeStarterDesignApply")]
    public Task<IActionResult> ApplyPost(string profileId, string designName, ThemeStarterDesignViewModel model)
        => SaveAsync(designName, profileId, model);

    private async Task<IActionResult> ShowAsync(string designName, string profileId)
    {
        if (!await _profileManager.CanDesignAsync())
        {
            return Forbid();
        }

        // What the form starts with: the values of the design, or the ones it was applied with, and sections for the
        // content the site has.
        var plan = await _designManager.PlanAsync(new ThemeStarterDesignRequest { DesignName = designName, ProfileId = profileId });

        if (plan.Design is null || (profileId is not null && plan.Profile is null))
        {
            return NotFound();
        }

        var model = new ThemeStarterDesignViewModel
        {
            Name = profileId is null ? plan.Design.DisplayName : null,
            Values = plan.Settings.Values,
            Sections = plan.Settings.Sections ?? [],
            InTheWay = plan.InTheWay,
            KeepSiteTemplates = plan.KeepsSiteTemplates,
        };

        return await ViewAsync(model, plan, profileId);
    }

    private async Task<IActionResult> SaveAsync(string designName, string profileId, ThemeStarterDesignViewModel model)
    {
        if (!await _profileManager.CanDesignAsync())
        {
            return Forbid();
        }

        await ReadPicturesAsync(designName, model);

        var request = new ThemeStarterDesignRequest
        {
            DesignName = designName,
            ProfileId = profileId,
            NewProfileName = model.Name,
            ReplaceExisting = model.ReplaceExisting,
            KeepSiteTemplates = model.KeepSiteTemplates,
            Settings = new ThemeStarterDesignSettings
            {
                Values = new Dictionary<string, string>(model.Values.Where(value => value.Key is not null).Select(value => KeyValuePair.Create(value.Key, value.Value ?? string.Empty)), StringComparer.OrdinalIgnoreCase),
                Sections = [.. model.Sections.Where(section => !string.IsNullOrEmpty(section.ContentType))],
            },
        };

        if (profileId is null && string.IsNullOrWhiteSpace(model.Name))
        {
            ModelState.AddModelError(nameof(model.Name), S["Enter a name."]);
        }

        if (!ModelState.IsValid)
        {
            return await ViewAsync(model, await _designManager.PlanAsync(request), profileId);
        }

        var (result, plan) = await _designManager.ApplyAsync(request);

        if (plan.Design is null || (profileId is not null && plan.Profile is null))
        {
            return NotFound();
        }

        if (result.Succeeded)
        {
            await _notifier.NotifyAsync(result, profileId is null
                ? H["The profile '{0}' is added with the design '{1}'. Visitors don't see it until you publish it.", model.Name.Trim(), plan.Design.DisplayName]
                : H["The design '{0}' is applied. Visitors see it when you publish the profile.", plan.Design.DisplayName]);

            return RedirectToAction("Index", "ThemeProfileItems", new { profileId = result.Id });
        }

        foreach (var error in result.Errors)
        {
            ModelState.AddModelError(string.Empty, error);
        }

        return await ViewAsync(model, plan, profileId);
    }

    // The media library's field posts a list of files, and the design takes a path.
    private async Task ReadPicturesAsync(string designName, ThemeStarterDesignViewModel model)
    {
        var design = (await _designManager.GetDesignsAsync()).FirstOrDefault(design => string.Equals(design.Name, designName, StringComparison.OrdinalIgnoreCase));

        foreach (var parameter in design?.Parameters.Where(parameter => parameter.Type == ThemeStarterDesignParameterType.Image) ?? [])
        {
            if (model.Values.TryGetValue(parameter.Name, out var value))
            {
                model.Values[parameter.Name] = StarterDesignPictures.ReadPath(value);
            }
        }
    }

    private async Task<IActionResult> ViewAsync(ThemeStarterDesignViewModel model, ThemeStarterDesignPlan plan, string profileId)
    {
        if (plan.Design is null || (profileId is not null && plan.Profile is null))
        {
            return NotFound();
        }

        model.Design = plan.Design;
        model.InTheWay = plan.InTheWay;
        model.SiteTemplates = plan.SiteTemplates;
        model.ReplacedSiteTemplates = plan.ReplacedSiteTemplates;
        // A form that is opened has no values of its own to be wrong.
        model.ValueErrors = ModelState.IsValid ? [] : plan.ValueErrors;
        model.CanChoosePictures = await _designManager.CanChoosePicturesAsync();
        model.Profile = profileId is null ? null : await _profileManager.GetSummaryAsync(profileId);
        model.IsApplied = string.Equals(plan.Profile?.StarterDesign?.Name, plan.Design.Name, StringComparison.OrdinalIgnoreCase);
        model.SectionTypes = await _designManager.ListSectionTypesAsync();
        model.Fonts = _designManager.ListFonts();

        // A row for each section there is room for.
        while (model.Sections.Count < plan.Design.MaxSections)
        {
            model.Sections.Add(new ThemeStarterDesignSection());
        }

        model.Editor = await _displayManager.BuildEditorAsync(model, _updateModelAccessor.ModelUpdater, isNew: profileId is null);

        return View("Edit", model);
    }
}
