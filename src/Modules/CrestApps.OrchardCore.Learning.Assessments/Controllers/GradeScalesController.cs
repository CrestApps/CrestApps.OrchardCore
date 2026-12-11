using CrestApps.OrchardCore.Learning.Assessments.Core.Services;
using CrestApps.OrchardCore.Learning.Assessments.Models;
using CrestApps.OrchardCore.Learning.Assessments.Services;
using CrestApps.OrchardCore.Learning.Assessments.ViewModels;
using Microsoft.AspNetCore.Authorization;
using Microsoft.AspNetCore.Mvc;
using Microsoft.AspNetCore.Mvc.Localization;
using Microsoft.AspNetCore.Routing;
using Microsoft.Extensions.Options;
using OrchardCore.Admin;
using OrchardCore.DisplayManagement;
using OrchardCore.DisplayManagement.ModelBinding;
using OrchardCore.DisplayManagement.Notify;
using OrchardCore.Modules;
using OrchardCore.Navigation;

namespace CrestApps.OrchardCore.Learning.Assessments.Controllers;

/// <summary>
/// Grade scales: their list and their editor.
/// </summary>
[Admin]
[Feature(AssessmentsConstants.Features.Gradebook)]
public sealed class GradeScalesController : Controller
{
    private readonly GradeScaleStore _store;
    private readonly GradeScaleEditor _editor;
    private readonly IAuthorizationService _authorizationService;
    private readonly INotifier _notifier;
    private readonly IDisplayManager<GradeScaleEditViewModel> _displayManager;
    private readonly IUpdateModelAccessor _updateModelAccessor;

    internal readonly IHtmlLocalizer H;

    /// <summary>
    /// Initializes a new instance of the <see cref="GradeScalesController"/> class.
    /// </summary>
    public GradeScalesController(
        GradeScaleStore store,
        GradeScaleEditor editor,
        IAuthorizationService authorizationService,
        INotifier notifier,
        IDisplayManager<GradeScaleEditViewModel> displayManager,
        IUpdateModelAccessor updateModelAccessor,
        IHtmlLocalizer<GradeScalesController> htmlLocalizer)
    {
        _store = store;
        _editor = editor;
        _authorizationService = authorizationService;
        _notifier = notifier;
        _displayManager = displayManager;
        _updateModelAccessor = updateModelAccessor;
        H = htmlLocalizer;
    }

    /// <summary>
    /// Lists the grade scales.
    /// </summary>
    [HttpGet]
    [Admin("learning/grade-scales", "LearningGradeScales")]
    public async Task<IActionResult> Index(PagerParameters pagerParameters, [FromServices] IOptions<PagerOptions> pagerOptions, [FromServices] IShapeFactory shapeFactory)
    {
        if (!await _authorizationService.AuthorizeAsync(User, AssessmentPermissions.ManageGradeScales))
        {
            return Forbid();
        }

        var pager = new Pager(pagerParameters, pagerOptions.Value);
        var all = (await _store.GetAllAsync()).OrderBy(scale => scale.Name, StringComparer.CurrentCultureIgnoreCase).ToList();

        return View(new GradeScaleListViewModel
        {
            List = new AdminListContext<GradeScale>
            {
                Source = all.Skip(pager.GetStartIndex()).Take(pager.PageSize).ToList(),
                Pager = await shapeFactory.PagerAsync(pager, all.Count, new RouteValueDictionary()),
            },
        });
    }

    /// <summary>
    /// Shows the editor of a new scale.
    /// </summary>
    [HttpGet]
    [Admin("learning/grade-scales/new", "LearningGradeScalesCreate")]
    public async Task<IActionResult> Create()
    {
        if (!await _authorizationService.AuthorizeAsync(User, AssessmentPermissions.ManageGradeScales))
        {
            return Forbid();
        }

        var model = new GradeScaleEditViewModel
        {
            Bands =
            [
                new GradeBandRowViewModel { MinPercent = 90, Label = "A", Passing = true },
                new GradeBandRowViewModel { MinPercent = 80, Label = "B", Passing = true },
                new GradeBandRowViewModel { MinPercent = 70, Label = "C", Passing = true },
                new GradeBandRowViewModel { MinPercent = 60, Label = "D", Passing = true },
                new GradeBandRowViewModel { MinPercent = 0, Label = "F", Passing = false },
            ],
        };

        model.Editor = await _displayManager.BuildEditorAsync(model, _updateModelAccessor.ModelUpdater, isNew: true);

        return View("Edit", model);
    }

    /// <summary>
    /// Shows the editor of a scale.
    /// </summary>
    [HttpGet]
    [Admin("learning/grade-scales/{id}", "LearningGradeScalesEdit")]
    public async Task<IActionResult> Edit(string id)
    {
        if (!await _authorizationService.AuthorizeAsync(User, AssessmentPermissions.ManageGradeScales))
        {
            return Forbid();
        }

        var scale = await _store.FindByIdAsync(id);

        if (scale is null)
        {
            return NotFound();
        }

        var model = new GradeScaleEditViewModel
        {
            Id = scale.ItemId,
            Name = scale.Name,
            Bands = scale.Bands.OrderByDescending(band => band.MinPercent).Select(band => new GradeBandRowViewModel { MinPercent = band.MinPercent, Label = band.Label, Passing = band.Passing }).ToList(),
        };

        model.Editor = await _displayManager.BuildEditorAsync(model, _updateModelAccessor.ModelUpdater, isNew: false);

        return View(model);
    }

    /// <summary>
    /// Saves a scale.
    /// </summary>
    [HttpPost]
    [Admin("learning/grade-scales/save", "LearningGradeScalesSave")]
    [ValidateAntiForgeryToken]
    public async Task<IActionResult> Save(GradeScaleEditViewModel model)
    {
        if (!await _authorizationService.AuthorizeAsync(User, AssessmentPermissions.ManageGradeScales))
        {
            return Forbid();
        }

        var scale = string.IsNullOrEmpty(model.Id) ? new GradeScale() : await _store.FindByIdAsync(model.Id);

        if (scale is null)
        {
            return NotFound();
        }

        model.Editor = await _displayManager.UpdateEditorAsync(model, _updateModelAccessor.ModelUpdater, isNew: string.IsNullOrEmpty(model.Id));

        var candidate = new GradeScale
        {
            ItemId = scale.ItemId,
            Name = model.Name,
            Bands = GradeScaleEditor.ToBands(model.Bands),
        };

        foreach (var (field, message) in await _editor.ValidateAsync(candidate, HttpContext.RequestAborted))
        {
            ModelState.AddModelError(field, message.Value);
        }

        if (!ModelState.IsValid)
        {
            return View("Edit", model);
        }

        scale.Name = candidate.Name;
        scale.Bands = candidate.Bands;

        await _editor.SaveAsync(scale, isNew: string.IsNullOrEmpty(scale.ItemId), HttpContext.RequestAborted);
        await _notifier.SuccessAsync(H["The grade scale is saved."]);

        return RedirectToAction(nameof(Index));
    }

    /// <summary>
    /// Deletes a scale.
    /// </summary>
    [HttpPost]
    [Admin("learning/grade-scales/{id}/delete", "LearningGradeScalesDelete")]
    [ValidateAntiForgeryToken]
    public async Task<IActionResult> Delete(string id)
    {
        if (!await _authorizationService.AuthorizeAsync(User, AssessmentPermissions.ManageGradeScales))
        {
            return Forbid();
        }

        var scale = await _store.FindByIdAsync(id);

        if (scale is null)
        {
            return NotFound();
        }

        await _store.DeleteAsync(scale);
        await _notifier.SuccessAsync(H["The grade scale was deleted."]);

        return RedirectToAction(nameof(Index));
    }
}
