using CrestApps.OrchardCore.PointOfSale.Models;
using CrestApps.OrchardCore.PointOfSale.Services;
using CrestApps.OrchardCore.PointOfSale.ViewModels;
using Microsoft.AspNetCore.Authorization;
using Microsoft.AspNetCore.Mvc;
using Microsoft.AspNetCore.Mvc.Localization;
using Microsoft.AspNetCore.Routing;
using Microsoft.Extensions.Localization;
using Microsoft.Extensions.Options;
using OrchardCore;
using OrchardCore.Admin;
using OrchardCore.DisplayManagement;
using OrchardCore.DisplayManagement.Handlers;
using OrchardCore.DisplayManagement.ModelBinding;
using OrchardCore.DisplayManagement.Notify;
using OrchardCore.Modules;
using OrchardCore.Navigation;

namespace CrestApps.OrchardCore.PointOfSale.Controllers;

/// <summary>
/// Commerce › Point of Sale › Departments: what registers ring amounts up in, without an item to track.
/// </summary>
/// <remarks>
/// Its routes start with their own prefix: the registers controller's <c>point-of-sale/{action}</c> would take
/// <c>point-of-sale/departments</c> as one of its actions.
/// </remarks>
[Admin("pos-departments/{action}/{itemId?}", "PosDepartments{action}")]
public sealed class PosDepartmentsAdminController : Controller
{
    private readonly IPosDepartmentStore _departments;
    private readonly PosDepartmentEditorRules _rules;
    private readonly IAuthorizationService _authorizationService;
    private readonly INotifier _notifier;
    private readonly IClock _clock;
    private readonly IDisplayManager<PosDepartment> _displayManager;
    private readonly IUpdateModelAccessor _updateModelAccessor;

    internal readonly IHtmlLocalizer H;
    internal readonly IStringLocalizer S;

    public PosDepartmentsAdminController(
        IPosDepartmentStore departments,
        PosDepartmentEditorRules rules,
        IAuthorizationService authorizationService,
        INotifier notifier,
        IClock clock,
        IDisplayManager<PosDepartment> displayManager,
        IUpdateModelAccessor updateModelAccessor,
        IHtmlLocalizer<PosDepartmentsAdminController> htmlLocalizer,
        IStringLocalizer<PosDepartmentsAdminController> stringLocalizer)
    {
        _departments = departments;
        _rules = rules;
        _authorizationService = authorizationService;
        _notifier = notifier;
        _clock = clock;
        _displayManager = displayManager;
        _updateModelAccessor = updateModelAccessor;
        H = htmlLocalizer;
        S = stringLocalizer;
    }

    [Admin("pos-departments", "PosDepartmentsIndex")]
    public async Task<IActionResult> Index(PagerParameters pagerParameters, [FromServices] IOptions<PagerOptions> pagerOptions, [FromServices] IShapeFactory shapeFactory)
    {
        if (!await _authorizationService.AuthorizeAsync(User, PosPermissions.ManageRegisters))
        {
            return Forbid();
        }

        var pager = new Pager(pagerParameters, pagerOptions.Value);
        var (count, departments) = await _departments.PageAsync(pager.GetStartIndex(), pager.PageSize, HttpContext.RequestAborted);
        var pagerShape = await shapeFactory.PagerAsync(pager, count, new RouteData());

        return View(new PosDepartmentsIndexViewModel
        {
            List = new AdminListContext<PosDepartment>
            {
                Source = departments,
                Pager = (IShape)pagerShape,
            },
        });
    }

    public async Task<IActionResult> Create()
    {
        if (!await _authorizationService.AuthorizeAsync(User, PosPermissions.ManageRegisters))
        {
            return Forbid();
        }

        var department = new PosDepartment { Position = await _rules.GetNextPositionAsync(HttpContext.RequestAborted) };

        return View("Edit", new PosDepartmentEditViewModel
        {
            Editor = await _displayManager.BuildEditorAsync(department, _updateModelAccessor.ModelUpdater, isNew: true),
        });
    }

    [HttpPost]
    [ActionName(nameof(Create))]
    public async Task<IActionResult> CreatePost()
    {
        if (!await _authorizationService.AuthorizeAsync(User, PosPermissions.ManageRegisters))
        {
            return Forbid();
        }

        var department = new PosDepartment { ItemId = IdGenerator.GenerateId(), CreatedUtc = _clock.UtcNow };
        var model = new PosDepartmentEditViewModel
        {
            Editor = await _displayManager.UpdateEditorAsync(department, _updateModelAccessor.ModelUpdater, isNew: true),
        };

        if (!ModelState.IsValid)
        {
            return View("Edit", model);
        }

        department.ModifiedUtc = _clock.UtcNow;
        await _departments.CreateAsync(department);
        await _notifier.SuccessAsync(H["The department was added. Registers show a key for it unless their keys are programmed."]);

        return RedirectToAction(nameof(Index));
    }

    public async Task<IActionResult> Edit(string itemId)
    {
        if (!await _authorizationService.AuthorizeAsync(User, PosPermissions.ManageRegisters))
        {
            return Forbid();
        }

        if (await _departments.FindByIdAsync(itemId) is not { } department)
        {
            return NotFound();
        }

        return View(new PosDepartmentEditViewModel
        {
            ItemId = department.ItemId,
            Editor = await _displayManager.BuildEditorAsync(department, _updateModelAccessor.ModelUpdater, isNew: false),
        });
    }

    [HttpPost]
    [ActionName(nameof(Edit))]
    public async Task<IActionResult> EditPost(string itemId)
    {
        if (!await _authorizationService.AuthorizeAsync(User, PosPermissions.ManageRegisters))
        {
            return Forbid();
        }

        if (await _departments.FindByIdAsync(itemId) is not { } department)
        {
            return NotFound();
        }

        var model = new PosDepartmentEditViewModel
        {
            ItemId = department.ItemId,
            Editor = await _displayManager.UpdateEditorAsync(department, _updateModelAccessor.ModelUpdater, isNew: false),
        };

        if (!ModelState.IsValid)
        {
            return View(model);
        }

        department.ModifiedUtc = _clock.UtcNow;
        await _departments.UpdateAsync(department);
        await _notifier.SuccessAsync(H["The department was saved."]);

        return RedirectToAction(nameof(Index));
    }

    [HttpPost]
    public async Task<IActionResult> Delete(string itemId)
    {
        if (!await _authorizationService.AuthorizeAsync(User, PosPermissions.ManageRegisters))
        {
            return Forbid();
        }

        if (await _departments.FindByIdAsync(itemId) is not { } department)
        {
            return NotFound();
        }

        // Sales keep the department's name on their lines, so removing it changes no sale; registers drop its key.
        await _departments.DeleteAsync(department);
        await _notifier.SuccessAsync(H["The department was removed. Its past sales keep its name."]);

        return RedirectToAction(nameof(Index));
    }
}
