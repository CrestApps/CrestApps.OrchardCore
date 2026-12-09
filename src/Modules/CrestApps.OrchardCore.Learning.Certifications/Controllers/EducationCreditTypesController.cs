using CrestApps.OrchardCore.Learning.Certifications.Core;
using CrestApps.OrchardCore.Learning.Certifications.Core.Services;
using CrestApps.OrchardCore.Learning.Certifications.Models;
using CrestApps.OrchardCore.Learning.Certifications.Services;
using CrestApps.OrchardCore.Learning.Certifications.ViewModels;
using Microsoft.AspNetCore.Authorization;
using Microsoft.AspNetCore.Mvc;
using Microsoft.AspNetCore.Mvc.Localization;
using OrchardCore.Admin;
using OrchardCore.DisplayManagement;
using OrchardCore.DisplayManagement.ModelBinding;
using OrchardCore.DisplayManagement.Notify;

namespace CrestApps.OrchardCore.Learning.Certifications.Controllers;

/// <summary>
/// The education credit types, such as CEU, CPD hours or PDU.
/// </summary>
public sealed class EducationCreditTypesController : Controller
{
    private readonly IAuthorizationService _authorizationService;
    private readonly IEducationCreditService _credits;
    private readonly INotifier _notifier;
    private readonly IDisplayManager<EducationCreditType> _displayManager;
    private readonly IUpdateModelAccessor _updateModelAccessor;

    internal readonly IHtmlLocalizer H;

    public EducationCreditTypesController(
        IAuthorizationService authorizationService,
        IEducationCreditService credits,
        INotifier notifier,
        IDisplayManager<EducationCreditType> displayManager,
        IUpdateModelAccessor updateModelAccessor,
        IHtmlLocalizer<EducationCreditTypesController> htmlLocalizer)
    {
        _authorizationService = authorizationService;
        _credits = credits;
        _notifier = notifier;
        _displayManager = displayManager;
        _updateModelAccessor = updateModelAccessor;
        H = htmlLocalizer;
    }

    [HttpGet]
    [Admin("learning/credit-types", "LearningCreditTypes")]
    public async Task<IActionResult> Index()
    {
        if (!await _authorizationService.AuthorizeAsync(User, LearningCertificationsPermissions.ManageEducationCredits))
        {
            return Forbid();
        }

        return View(new EducationCreditTypeListViewModel
        {
            List = new AdminListContext<EducationCreditType> { Source = (await _credits.ListTypesAsync(HttpContext.RequestAborted)).ToList() },
        });
    }

    [HttpGet]
    [Admin("learning/credit-types/edit/{id?}", "LearningCreditTypesEdit")]
    public async Task<IActionResult> Edit(string id)
    {
        if (!await _authorizationService.AuthorizeAsync(User, LearningCertificationsPermissions.ManageEducationCredits))
        {
            return Forbid();
        }

        var type = new EducationCreditType();

        if (!string.IsNullOrEmpty(id))
        {
            type = await _credits.FindTypeAsync(id, HttpContext.RequestAborted);

            if (type is null)
            {
                return NotFound();
            }
        }

        var model = new EducationCreditTypeEditViewModel { Id = type.ItemId, Name = type.Name };

        model.Editor = await _displayManager.BuildEditorAsync(type, _updateModelAccessor.ModelUpdater, isNew: string.IsNullOrEmpty(id));

        return View(model);
    }

    [HttpPost]
    [ActionName(nameof(Edit))]
    [Admin("learning/credit-types/edit/{id?}", "LearningCreditTypesEdit")]
    public async Task<IActionResult> EditPost(EducationCreditTypeEditViewModel model)
    {
        if (!await _authorizationService.AuthorizeAsync(User, LearningCertificationsPermissions.ManageEducationCredits))
        {
            return Forbid();
        }

        var type = string.IsNullOrEmpty(model.Id) ? new EducationCreditType() : await _credits.FindTypeAsync(model.Id, HttpContext.RequestAborted);

        if (type is null)
        {
            return NotFound();
        }

        model.Editor = await _displayManager.UpdateEditorAsync(type, _updateModelAccessor.ModelUpdater, isNew: string.IsNullOrEmpty(model.Id));

        var errors = await _credits.SaveTypeAsync(type, HttpContext.RequestAborted);

        foreach (var error in errors)
        {
            ModelState.AddModelError(string.Empty, error);
        }

        if (errors.Count > 0)
        {
            return View(model);
        }

        await _notifier.SuccessAsync(H["The credit type has been saved."]);

        return RedirectToAction(nameof(Index));
    }

    [HttpPost]
    [Admin("learning/credit-types/delete/{id}", "LearningCreditTypesDelete")]
    public async Task<IActionResult> Delete(string id, [FromServices] EducationCreditTypeUsage usage)
    {
        if (!await _authorizationService.AuthorizeAsync(User, LearningCertificationsPermissions.ManageEducationCredits))
        {
            return Forbid();
        }

        // A type a certification requires or a course awards stays: they would require or award nothing.
        if (await usage.DescribeInUseAsync(id, HttpContext.RequestAborted) is { } inUse)
        {
            await _notifier.ErrorAsync(H["{0}", inUse]);

            return RedirectToAction(nameof(Index));
        }

        if (!await _credits.DeleteTypeAsync(id, HttpContext.RequestAborted))
        {
            return NotFound();
        }

        await _notifier.SuccessAsync(H["The credit type has been deleted. Credits already earned stay."]);

        return RedirectToAction(nameof(Index));
    }
}
