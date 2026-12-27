using System.Security.Claims;
using CrestApps.Core.Services;
using CrestApps.OrchardCore.Core.Models;
using CrestApps.OrchardCore.Projects.Models;
using CrestApps.OrchardCore.Projects.Services;
using Microsoft.AspNetCore.Authorization;
using Microsoft.AspNetCore.Mvc;
using Microsoft.AspNetCore.Mvc.Localization;
using OrchardCore.Admin;
using OrchardCore.DisplayManagement;
using OrchardCore.DisplayManagement.ModelBinding;
using OrchardCore.DisplayManagement.Notify;

namespace CrestApps.OrchardCore.Projects.Controllers;

/// <summary>
/// The change orders of a project: write a draft, submit it for approval, approve or reject it. Writing one takes the
/// right to change the project; deciding one takes <see cref="ProjectsPermissions.ApproveChangeOrders"/> on a project one
/// may see, of someone else's change order that no approval request still decides.
/// </summary>
[Admin]
public sealed class ChangeOrdersController : Controller
{
    private readonly IProjectService _projects;
    private readonly IChangeOrderService _changeOrders;
    private readonly IProjectAccessService _access;
    private readonly ICatalogManager<ChangeOrder> _manager;
    private readonly IDisplayManager<ChangeOrder> _displayManager;
    private readonly IUpdateModelAccessor _updateModelAccessor;
    private readonly IAuthorizationService _authorizationService;
    private readonly INotifier _notifier;

    internal readonly IHtmlLocalizer H;

    /// <summary>
    /// Initializes a new instance of the <see cref="ChangeOrdersController"/> class.
    /// </summary>
    public ChangeOrdersController(
        IProjectService projects,
        IChangeOrderService changeOrders,
        IProjectAccessService access,
        ICatalogManager<ChangeOrder> manager,
        IDisplayManager<ChangeOrder> displayManager,
        IUpdateModelAccessor updateModelAccessor,
        IAuthorizationService authorizationService,
        INotifier notifier,
        IHtmlLocalizer<ChangeOrdersController> htmlLocalizer)
    {
        _projects = projects;
        _changeOrders = changeOrders;
        _access = access;
        _manager = manager;
        _displayManager = displayManager;
        _updateModelAccessor = updateModelAccessor;
        _authorizationService = authorizationService;
        _notifier = notifier;
        H = htmlLocalizer;
    }

    /// <summary>
    /// Shows the editor of a new change order of a project.
    /// </summary>
    /// <param name="projectId">The project.</param>
    [Admin("projects/detail/{projectId}/change-orders/create", "ChangeOrdersCreate")]
    public async Task<IActionResult> Create(string projectId)
    {
        if (await EditableProjectAsync(projectId) is not { } project)
        {
            return Forbid();
        }

        var changeOrder = await NewAsync(project);

        ViewData["Project"] = project;

        return View(new EditCatalogEntryViewModel
        {
            Editor = await _displayManager.BuildEditorAsync(changeOrder, _updateModelAccessor.ModelUpdater, isNew: true),
        });
    }

    /// <summary>
    /// Saves a new change order as a draft.
    /// </summary>
    /// <param name="projectId">The project.</param>
    [HttpPost]
    [ActionName(nameof(Create))]
    [Admin("projects/detail/{projectId}/change-orders/create", "ChangeOrdersCreate")]
    public async Task<IActionResult> CreatePost(string projectId)
    {
        if (await EditableProjectAsync(projectId) is not { } project)
        {
            return Forbid();
        }

        var changeOrder = await NewAsync(project);
        var editor = await _displayManager.UpdateEditorAsync(changeOrder, _updateModelAccessor.ModelUpdater, isNew: true);

        if (ModelState.IsValid)
        {
            var result = await _changeOrders.CreateAsync(changeOrder, HttpContext.RequestAborted);

            if (result.Succeeded)
            {
                await _notifier.SuccessAsync(H["The change order {0} has been added as a draft. Submit it for approval when it is ready.", result.Value.Number]);

                return RedirectToAction(nameof(ProjectsController.Display), "Projects", new { id = projectId, tab = "changes" });
            }

            foreach (var error in result.Errors)
            {
                ModelState.AddModelError(string.Empty, error);
            }
        }

        ViewData["Project"] = project;

        return View(new EditCatalogEntryViewModel { Editor = editor });
    }

    /// <summary>
    /// Shows the editor of a draft change order.
    /// </summary>
    /// <param name="id">The change order.</param>
    [Admin("projects/change-orders/{id}/edit", "ChangeOrdersEdit")]
    public async Task<IActionResult> Edit(string id)
    {
        if (await DraftAsync(id) is not { } changeOrder || await EditableProjectAsync(changeOrder.ProjectId) is not { } project)
        {
            return Forbid();
        }

        ViewData["Project"] = project;

        return View(new EditCatalogEntryViewModel
        {
            DisplayName = changeOrder.Title,
            Editor = await _displayManager.BuildEditorAsync(changeOrder, _updateModelAccessor.ModelUpdater, isNew: false),
        });
    }

    /// <summary>
    /// Saves a draft change order.
    /// </summary>
    /// <param name="id">The change order.</param>
    [HttpPost]
    [ActionName(nameof(Edit))]
    [Admin("projects/change-orders/{id}/edit", "ChangeOrdersEdit")]
    public async Task<IActionResult> EditPost(string id)
    {
        if (await DraftAsync(id) is not { } changeOrder || await EditableProjectAsync(changeOrder.ProjectId) is not { } project)
        {
            return Forbid();
        }

        var editor = await _displayManager.UpdateEditorAsync(changeOrder, _updateModelAccessor.ModelUpdater, isNew: false);

        if (ModelState.IsValid)
        {
            var validation = await _manager.ValidateAsync(changeOrder, HttpContext.RequestAborted);

            if (validation.Succeeded)
            {
                await _manager.UpdateAsync(changeOrder, null, HttpContext.RequestAborted);
                await _notifier.SuccessAsync(H["The change order has been updated."]);

                return RedirectToAction(nameof(ProjectsController.Display), "Projects", new { id = changeOrder.ProjectId, tab = "changes" });
            }

            foreach (var error in validation.Errors)
            {
                ModelState.AddModelError(string.Empty, error.ErrorMessage);
            }
        }

        ViewData["Project"] = project;

        return View(new EditCatalogEntryViewModel { DisplayName = changeOrder.Title, Editor = editor });
    }

    /// <summary>
    /// Submits a draft change order for approval.
    /// </summary>
    /// <param name="id">The change order.</param>
    [HttpPost]
    [Admin("projects/change-orders/{id}/submit", "ChangeOrdersSubmit")]
    public async Task<IActionResult> Submit(string id)
    {
        if (await _manager.FindByIdAsync(id, HttpContext.RequestAborted) is not { } changeOrder || await EditableProjectAsync(changeOrder.ProjectId) is null)
        {
            return Forbid();
        }

        var result = await _changeOrders.SubmitAsync(id, User, HttpContext.RequestAborted);

        await NotifyAsync(result, H["The change order has been submitted for approval."]);

        return RedirectToAction(nameof(ProjectsController.Display), "Projects", new { id = changeOrder.ProjectId, tab = "changes" });
    }

    /// <summary>
    /// Approves a submitted change order: its budget line is added to the project.
    /// </summary>
    /// <param name="id">The change order.</param>
    /// <param name="note">The approver's note.</param>
    [HttpPost]
    [Admin("projects/change-orders/{id}/approve", "ChangeOrdersApprove")]
    public async Task<IActionResult> Approve(string id, string note)
    {
        if (await DecidableAsync(id) is not { } changeOrder)
        {
            return Forbid();
        }

        if (await IsHeldAsync(changeOrder))
        {
            return RedirectToAction(nameof(ProjectsController.Display), "Projects", new { id = changeOrder.ProjectId, tab = "changes" });
        }

        var result = await _changeOrders.ApproveAsync(id, User.Identity?.Name, note, HttpContext.RequestAborted);

        await NotifyAsync(result, H["The change order has been approved and added to the budget."]);

        return RedirectToAction(nameof(ProjectsController.Display), "Projects", new { id = changeOrder.ProjectId, tab = "changes" });
    }

    /// <summary>
    /// Rejects a submitted change order.
    /// </summary>
    /// <param name="id">The change order.</param>
    /// <param name="note">Why.</param>
    [HttpPost]
    [Admin("projects/change-orders/{id}/reject", "ChangeOrdersReject")]
    public async Task<IActionResult> Reject(string id, string note)
    {
        if (await DecidableAsync(id) is not { } changeOrder)
        {
            return Forbid();
        }

        if (await IsHeldAsync(changeOrder))
        {
            return RedirectToAction(nameof(ProjectsController.Display), "Projects", new { id = changeOrder.ProjectId, tab = "changes" });
        }

        var result = await _changeOrders.RejectAsync(id, User.Identity?.Name, note, HttpContext.RequestAborted);

        await NotifyAsync(result, H["The change order has been rejected."]);

        return RedirectToAction(nameof(ProjectsController.Display), "Projects", new { id = changeOrder.ProjectId, tab = "changes" });
    }

    /// <summary>
    /// Deletes a draft change order.
    /// </summary>
    /// <param name="id">The change order.</param>
    [HttpPost]
    [Admin("projects/change-orders/{id}/delete", "ChangeOrdersDelete")]
    public async Task<IActionResult> Delete(string id)
    {
        if (await DraftAsync(id) is not { } changeOrder || await EditableProjectAsync(changeOrder.ProjectId) is null)
        {
            return Forbid();
        }

        await _manager.DeleteAsync(changeOrder, HttpContext.RequestAborted);
        await _notifier.SuccessAsync(H["The change order has been deleted."]);

        return RedirectToAction(nameof(ProjectsController.Display), "Projects", new { id = changeOrder.ProjectId, tab = "changes" });
    }

    private async Task<ChangeOrder> NewAsync(Project project)
    {
        var changeOrder = await _manager.NewAsync(cancellationToken: HttpContext.RequestAborted);

        changeOrder.ProjectId = project.ItemId;

        return changeOrder;
    }

    private async Task<ChangeOrder> DraftAsync(string id)
        => await _manager.FindByIdAsync(id, HttpContext.RequestAborted) is { Status: ChangeOrderStatus.Draft } changeOrder ? changeOrder : null;

    private async Task<ChangeOrder> DecidableAsync(string id)
        => await _manager.FindByIdAsync(id, HttpContext.RequestAborted) is { } changeOrder
            && await _projects.FindAsync(changeOrder.ProjectId, HttpContext.RequestAborted) is { } project
            && await _access.CanViewAsync(User, project, HttpContext.RequestAborted)
            && await _authorizationService.AuthorizeAsync(User, ProjectsPermissions.ApproveChangeOrders)
                ? changeOrder
                : null;

    // Tells the user why someone else decides the change order, when that is so.
    private async Task<bool> IsHeldAsync(ChangeOrder changeOrder)
    {
        if (await _changeOrders.GetDecisionBlockerAsync(changeOrder, User.FindFirstValue(ClaimTypes.NameIdentifier), HttpContext.RequestAborted) is not { } blocker)
        {
            return false;
        }

        await _notifier.WarningAsync(H["{0}", blocker]);

        return true;
    }

    private async Task<Project> EditableProjectAsync(string projectId)
        => await _projects.FindAsync(projectId, HttpContext.RequestAborted) is { } project && await _access.CanEditAsync(User, project, HttpContext.RequestAborted)
            ? project
            : null;

    private async Task NotifyAsync(ProjectResult<ChangeOrder> result, LocalizedHtmlString success)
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
