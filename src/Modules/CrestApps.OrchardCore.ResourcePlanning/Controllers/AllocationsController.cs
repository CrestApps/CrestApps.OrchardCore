using System.Globalization;
using CrestApps.Core.Services;
using CrestApps.OrchardCore.Core;
using CrestApps.OrchardCore.Core.Models;
using CrestApps.OrchardCore.Core.Validation;
using CrestApps.OrchardCore.Records;
using CrestApps.OrchardCore.ResourcePlanning.Core.Services;
using CrestApps.OrchardCore.ResourcePlanning.Models;
using CrestApps.OrchardCore.ResourcePlanning.Services;
using CrestApps.OrchardCore.ResourcePlanning.ViewModels;
using Microsoft.AspNetCore.Authorization;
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

namespace CrestApps.OrchardCore.ResourcePlanning.Controllers;

/// <summary>
/// The allocations page under Workforce: the allocations of the people the user may see, and the editor that books,
/// changes and releases them through the allocation service.
/// </summary>
[Admin]
public sealed class AllocationsController : Controller
{
    private readonly IAllocationService _allocations;
    private readonly AllocationStore _store;
    private readonly ICatalogManager<Allocation> _manager;
    private readonly IResourcePlanningAccessService _access;
    private readonly IAuthorizationService _authorizationService;
    private readonly IDisplayManager<Allocation> _displayManager;
    private readonly IUpdateModelAccessor _updateModelAccessor;
    private readonly ResourcePlanningLabels _labels;
    private readonly AllocationEditorState _state;
    private readonly IShapeFactory _shapeFactory;
    private readonly PagerOptions _pagerOptions;
    private readonly INotifier _notifier;

    internal readonly IHtmlLocalizer H;
    internal readonly IStringLocalizer S;

    /// <summary>
    /// Initializes a new instance of the <see cref="AllocationsController"/> class.
    /// </summary>
    public AllocationsController(
        IAllocationService allocations,
        AllocationStore store,
        ICatalogManager<Allocation> manager,
        IResourcePlanningAccessService access,
        IAuthorizationService authorizationService,
        IDisplayManager<Allocation> displayManager,
        IUpdateModelAccessor updateModelAccessor,
        ResourcePlanningLabels labels,
        AllocationEditorState state,
        IShapeFactory shapeFactory,
        IOptions<PagerOptions> pagerOptions,
        INotifier notifier,
        IHtmlLocalizer<AllocationsController> htmlLocalizer,
        IStringLocalizer<AllocationsController> stringLocalizer)
    {
        _allocations = allocations;
        _store = store;
        _manager = manager;
        _access = access;
        _authorizationService = authorizationService;
        _displayManager = displayManager;
        _updateModelAccessor = updateModelAccessor;
        _labels = labels;
        _state = state;
        _shapeFactory = shapeFactory;
        _pagerOptions = pagerOptions.Value;
        _notifier = notifier;
        H = htmlLocalizer;
        S = stringLocalizer;
    }

    /// <summary>
    /// Lists the allocations of the people the user may see.
    /// </summary>
    /// <param name="options">The filters.</param>
    /// <param name="pagerParameters">The page.</param>
    [Admin("resource-planning/allocations", "AllocationsIndex")]
    public async Task<IActionResult> Index(AllocationListViewModel options, PagerParameters pagerParameters)
    {
        if (await _access.GetScopeAsync(User, HttpContext.RequestAborted) is not { } scope)
        {
            return Forbid();
        }

        options ??= new AllocationListViewModel();

        var pager = new Pager(pagerParameters, _pagerOptions);
        var (allocations, count) = await _store.ListAsync(scope, new AllocationListQuery
        {
            Status = options.Status,
            Kind = options.Kind,
            ConflictsOnly = options.Conflicts,
            StaffMemberIds = string.IsNullOrEmpty(options.StaffMemberId) ? [] : [options.StaffMemberId],
            Skip = pager.GetStartIndex(),
            Take = pager.PageSize,
        }, HttpContext.RequestAborted);

        await _labels.LoadAsync(allocations, User, HttpContext.RequestAborted);

        var routeData = new RouteData();

        routeData.Values.TryAdd(nameof(options.Status), options.Status?.ToString() ?? string.Empty);

        if (options.Kind is { } kind)
        {
            routeData.Values.TryAdd(nameof(options.Kind), kind.ToString());
        }

        if (options.Conflicts)
        {
            routeData.Values.TryAdd(nameof(options.Conflicts), "true");
        }

        if (!string.IsNullOrEmpty(options.StaffMemberId))
        {
            routeData.Values.TryAdd(nameof(options.StaffMemberId), options.StaffMemberId);
        }

        options.CanCreate = await _authorizationService.AuthorizeAsync(User, ResourcePlanningPermissions.ManageAllocations);
        options.List = new AdminListContext<Allocation>
        {
            Source = allocations,
            ToolbarActions = await _shapeFactory.CreateAdminListFiltersAsync(
                "Allocations",
                "allocations-filter",
                new AdminListFilter(nameof(options.Status),
                [
                    new SelectListItem(S["Any status"], string.Empty, options.Status is null),
                    new SelectListItem(S["Booking time"], nameof(AllocationStatus.Active), options.Status == AllocationStatus.Active),
                    new SelectListItem(S["Released"], nameof(AllocationStatus.Released), options.Status == AllocationStatus.Released),
                ], S["Status"], S["Status"]),
                new AdminListFilter(nameof(options.Kind),
                [
                    new SelectListItem(S["Tentative and confirmed"], string.Empty, options.Kind is null),
                    new SelectListItem(S["Tentative"], nameof(AllocationKind.Soft), options.Kind == AllocationKind.Soft),
                    new SelectListItem(S["Confirmed"], nameof(AllocationKind.Hard), options.Kind == AllocationKind.Hard),
                ], S["Kind"], S["Kind"]),
                new AdminListFilter(nameof(options.Conflicts),
                [
                    new SelectListItem(S["All"], "false", !options.Conflicts),
                    new SelectListItem(S["Over capacity"], "true", options.Conflicts),
                ], S["Show"], S["Show"])),
            Pager = await _shapeFactory.PagerAsync(pager, count, routeData),
        };

        return View(options);
    }

    /// <summary>
    /// Shows the editor of a new allocation, filled from the board's choice when given.
    /// </summary>
    /// <param name="workItem">The work, as Kind:Id.</param>
    /// <param name="staffMemberId">The person.</param>
    /// <param name="workRoleId">The work role.</param>
    /// <param name="start">The first day, yyyy-MM-dd.</param>
    /// <param name="end">The last day, yyyy-MM-dd.</param>
    /// <param name="returnUrl">Where to go after saving.</param>
    [Admin("resource-planning/allocations/create", "AllocationsCreate")]
    public async Task<IActionResult> Create(string workItem, string staffMemberId, string workRoleId, string start, string end, string returnUrl)
    {
        if (!await _authorizationService.AuthorizeAsync(User, ResourcePlanningPermissions.ManageAllocations))
        {
            return Forbid();
        }

        var allocation = await _manager.NewAsync();

        allocation.WorkItem = RecordRef.TryParse(workItem, out var item) ? item : default;
        allocation.StaffMemberId = string.IsNullOrEmpty(staffMemberId) ? null : staffMemberId;
        allocation.WorkRoleId = string.IsNullOrEmpty(workRoleId) ? null : workRoleId;
        allocation.StartDate = ParseDate(start) ?? default;
        allocation.EndDate = ParseDate(end) ?? allocation.StartDate;
        _state.AssignWorkItem = !allocation.WorkItem.IsEmpty && !string.IsNullOrEmpty(allocation.WorkRoleId);

        return View(new EditCatalogEntryViewModel
        {
            DisplayName = S["New allocation"],
            Editor = await _displayManager.BuildEditorAsync(allocation, _updateModelAccessor.ModelUpdater, isNew: true),
        });
    }

    /// <summary>
    /// Books a new allocation.
    /// </summary>
    /// <param name="returnUrl">Where to go after saving.</param>
    [HttpPost]
    [ActionName(nameof(Create))]
    [Admin("resource-planning/allocations/create", "AllocationsCreate")]
    public async Task<IActionResult> CreatePost(string returnUrl)
    {
        if (!await _authorizationService.AuthorizeAsync(User, ResourcePlanningPermissions.ManageAllocations))
        {
            return Forbid();
        }

        var allocation = await _manager.NewAsync();
        var editor = await _displayManager.UpdateEditorAsync(allocation, _updateModelAccessor.ModelUpdater, isNew: true);

        // The allocation's rules are checked here, on what the editor bound, so they show on their fields.
        await CatalogEntryValidation.ValidateAsync(_manager, allocation, _updateModelAccessor.ModelUpdater, nameof(Allocation), HttpContext.RequestAborted);

        if (ModelState.IsValid)
        {
            var result = await _allocations.BookAsync(RequestOf(allocation), User, HttpContext.RequestAborted);

            if (result.Succeeded)
            {
                await NotifyAsync(result, H["The hours have been booked."]);

                return Back(returnUrl);
            }

            AddErrors(result);
        }

        return View(new EditCatalogEntryViewModel { DisplayName = S["New allocation"], Editor = editor });
    }

    /// <summary>
    /// Shows the editor of an allocation.
    /// </summary>
    /// <param name="id">The allocation.</param>
    /// <param name="returnUrl">Where to go after saving.</param>
    [Admin("resource-planning/allocations/edit/{id}", "AllocationsEdit")]
    public async Task<IActionResult> Edit(string id, string returnUrl)
    {
        if (await _allocations.FindAsync(id, HttpContext.RequestAborted) is not { } allocation)
        {
            return NotFound();
        }

        if (!await _access.CanManageAsync(User, allocation.StaffMemberId, HttpContext.RequestAborted))
        {
            return Forbid();
        }

        return View(new EditCatalogEntryViewModel
        {
            DisplayName = S["Allocation"],
            Editor = await _displayManager.BuildEditorAsync(allocation, _updateModelAccessor.ModelUpdater, isNew: false),
        });
    }

    /// <summary>
    /// Changes an allocation: moves, resizes, reassigns or confirms it.
    /// </summary>
    /// <param name="id">The allocation.</param>
    /// <param name="returnUrl">Where to go after saving.</param>
    [HttpPost]
    [ActionName(nameof(Edit))]
    [Admin("resource-planning/allocations/edit/{id}", "AllocationsEdit")]
    public async Task<IActionResult> EditPost(string id, string returnUrl)
    {
        if (await _allocations.FindAsync(id, HttpContext.RequestAborted) is not { } allocation)
        {
            return NotFound();
        }

        if (!await _access.CanManageAsync(User, allocation.StaffMemberId, HttpContext.RequestAborted))
        {
            return Forbid();
        }

        var editor = await _displayManager.UpdateEditorAsync(allocation, _updateModelAccessor.ModelUpdater, isNew: false);

        // The allocation's rules are checked here, on what the editor bound, so they show on their fields.
        await CatalogEntryValidation.ValidateAsync(_manager, allocation, _updateModelAccessor.ModelUpdater, nameof(Allocation), HttpContext.RequestAborted);

        if (ModelState.IsValid)
        {
            var result = await _allocations.ChangeAsync(id, RequestOf(allocation), User, HttpContext.RequestAborted);

            if (result.Succeeded)
            {
                await NotifyAsync(result, H["The allocation has been changed."]);

                return Back(returnUrl);
            }

            AddErrors(result);
        }

        return View(new EditCatalogEntryViewModel { DisplayName = S["Allocation"], Editor = editor });
    }

    /// <summary>
    /// Releases an allocation: it no longer books time.
    /// </summary>
    /// <param name="id">The allocation.</param>
    /// <param name="returnUrl">Where to go after.</param>
    [HttpPost]
    [Admin("resource-planning/allocations/release/{id}", "AllocationsRelease")]
    public async Task<IActionResult> Release(string id, string returnUrl)
    {
        if (await _allocations.FindAsync(id, HttpContext.RequestAborted) is not { } allocation)
        {
            return NotFound();
        }

        if (!await _access.CanManageAsync(User, allocation.StaffMemberId, HttpContext.RequestAborted))
        {
            return Forbid();
        }

        var result = await _allocations.ReleaseAsync(id, S["Released by hand."], User, HttpContext.RequestAborted);

        if (result.Succeeded)
        {
            await _notifier.SuccessAsync(H["The allocation has been released."]);
        }
        else
        {
            await _notifier.ErrorAsync(H["{0}", string.Join(" ", result.Errors)]);
        }

        return Back(returnUrl);
    }

    /// <summary>
    /// Deletes an allocation booked by mistake.
    /// </summary>
    /// <param name="id">The allocation.</param>
    [HttpPost]
    [Admin("resource-planning/allocations/delete/{id}", "AllocationsDelete")]
    public async Task<IActionResult> Delete(string id)
    {
        if (await _allocations.FindAsync(id, HttpContext.RequestAborted) is not { } allocation)
        {
            return RedirectToAction(nameof(Index));
        }

        if (!await _access.CanManageAsync(User, allocation.StaffMemberId, HttpContext.RequestAborted))
        {
            return Forbid();
        }

        await _manager.DeleteAsync(allocation);
        await _notifier.SuccessAsync(H["The allocation has been deleted."]);

        return RedirectToAction(nameof(Index));
    }

    private AllocationRequest RequestOf(Allocation allocation)
        => new()
        {
            WorkItem = allocation.WorkItem,
            StaffMemberId = allocation.StaffMemberId,
            WorkRoleId = allocation.WorkRoleId,
            StartDate = allocation.StartDate,
            EndDate = allocation.EndDate,
            MinutesPerDay = allocation.MinutesPerDay,
            TotalMinutes = allocation.TotalMinutes,
            Kind = allocation.Kind,
            OverrideReason = allocation.OverrideReason,
            Notes = allocation.Notes,
            AssignWorkItem = _state.AssignWorkItem,
        };

    private async Task NotifyAsync(AllocationResult result, LocalizedHtmlString message)
    {
        await _notifier.SuccessAsync(message);

        if (result.OverallocatedDates.Count > 0)
        {
            await _notifier.WarningAsync(H["The person is over capacity on {0}.", string.Join(", ", result.OverallocatedDates.Select(date => date.ToString("d", CultureInfo.CurrentCulture)))]);
        }

        foreach (var warning in result.Warnings)
        {
            await _notifier.WarningAsync(H["{0}", warning]);
        }
    }

    private void AddErrors(AllocationResult result)
    {
        foreach (var error in result.Errors)
        {
            ModelState.AddModelError(string.Empty, error);
        }
    }

    private IActionResult Back(string returnUrl)
        => !string.IsNullOrEmpty(returnUrl) && Url.IsLocalUrl(returnUrl) ? LocalRedirect(returnUrl) : RedirectToAction(nameof(Index));

    private static DateOnly? ParseDate(string value)
        => DateOnly.TryParseExact(value, "yyyy-MM-dd", CultureInfo.InvariantCulture, DateTimeStyles.None, out var date) ? date : null;
}
