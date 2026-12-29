using System.Globalization;
using System.Security.Claims;
using CrestApps.OrchardCore.Core;
using CrestApps.OrchardCore.Core.Models;
using CrestApps.OrchardCore.TimeTracker.Approvals.Services;
using CrestApps.OrchardCore.TimeTracker.Approvals.ViewModels;
using CrestApps.OrchardCore.TimeTracker.Core.Indexes;
using CrestApps.OrchardCore.TimeTracker.Core.Services;
using CrestApps.OrchardCore.TimeTracker.Models;
using CrestApps.OrchardCore.TimeTracker.Services;
using Microsoft.AspNetCore.Authorization;
using Microsoft.AspNetCore.Mvc;
using Microsoft.AspNetCore.Mvc.Localization;
using Microsoft.AspNetCore.Mvc.Rendering;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.Options;
using OrchardCore.Admin;
using OrchardCore.DisplayManagement;
using OrchardCore.DisplayManagement.ModelBinding;
using OrchardCore.DisplayManagement.Notify;
using OrchardCore.Modules;
using OrchardCore.Navigation;

namespace CrestApps.OrchardCore.TimeTracker.Approvals.Controllers;

/// <summary>
/// Time approvals: My Week with its Submit button, the list of approvals one may see, an approval's page, and the
/// recall and posting commands.
/// </summary>
[Admin]
public sealed class TimeApprovalsController : Controller
{
    private readonly IAuthorizationService _authorizationService;
    private readonly ITimeApprovalService _approvals;
    private readonly ITimeApprovalAccessService _access;
    private readonly TimeApprovalStore _store;
    private readonly IDisplayManager<TimeApproval> _displayManager;
    private readonly IUpdateModelAccessor _updateModelAccessor;
    private readonly IEnumerable<ITimeEntryPostingService> _posting;
    private readonly ILocalClock _localClock;
    private readonly INotifier _notifier;

    internal readonly IHtmlLocalizer H;

    public TimeApprovalsController(
        IAuthorizationService authorizationService,
        ITimeApprovalService approvals,
        ITimeApprovalAccessService access,
        TimeApprovalStore store,
        IDisplayManager<TimeApproval> displayManager,
        IUpdateModelAccessor updateModelAccessor,
        IEnumerable<ITimeEntryPostingService> posting,
        ILocalClock localClock,
        INotifier notifier,
        IHtmlLocalizer<TimeApprovalsController> htmlLocalizer)
    {
        _authorizationService = authorizationService;
        _approvals = approvals;
        _access = access;
        _store = store;
        _displayManager = displayManager;
        _updateModelAccessor = updateModelAccessor;
        _posting = posting;
        _localClock = localClock;
        _notifier = notifier;
        H = htmlLocalizer;
    }

    /// <summary>
    /// Shows the signed-in person's period of a day, by day, with Submit.
    /// </summary>
    [Admin("time/my/week", "TimeTrackerMyWeek")]
    public async Task<IActionResult> Week(string date)
    {
        if (!await _authorizationService.AuthorizeAsync(User, TimeTrackerPermissions.SubmitTime))
        {
            return Forbid();
        }

        var userId = User.FindFirstValue(ClaimTypes.NameIdentifier);
        var day = DateOnly.TryParseExact(date, "yyyy-MM-dd", CultureInfo.InvariantCulture, DateTimeStyles.None, out var parsed)
            ? parsed
            : DateOnly.FromDateTime((await _localClock.GetLocalNowAsync()).DateTime);
        var approval = await ((TimeApprovalService)_approvals).GetOrNewAsync(userId, day, HttpContext.RequestAborted);
        var (days, total, billable) = await HttpContext.RequestServices.GetRequiredService<TimeApprovalPeriodReader>().ReadAsync(userId, approval.PeriodStart, approval.PeriodEnd, approval.TimeZoneId, cancellationToken: HttpContext.RequestAborted);
        var running = days.SelectMany(d => d.Entries).Any(entry => entry.Entry.IsOpen);
        var model = new MyWeekViewModel
        {
            Approval = approval.Status == TimeApprovalStatus.Open && await _store.FindByIdAsync(approval.ItemId, HttpContext.RequestAborted) is null ? null : approval,
            PeriodStart = approval.PeriodStart,
            PeriodEnd = approval.PeriodEnd,
            TimeZoneId = approval.TimeZoneId,
            Days = days,
            TotalMinutes = total,
            BillableMinutes = billable,
            CanSubmit = approval.IsEditable && total > 0 && !running,
            CanRecall = approval.Status == TimeApprovalStatus.Submitted,
            SubmitHint = running ? H["Clock out first: time still running can't be submitted."].Value : total == 0 ? H["There is no time in this period to submit."].Value : null,
        };

        return View(model);
    }

    /// <summary>
    /// Submits the signed-in person's period of a day.
    /// </summary>
    [HttpPost]
    [Admin("time/my/week/submit", "TimeTrackerMyWeekSubmit")]
    public async Task<IActionResult> Submit(string date)
    {
        if (!await _authorizationService.AuthorizeAsync(User, TimeTrackerPermissions.SubmitTime))
        {
            return Forbid();
        }

        if (!DateOnly.TryParseExact(date, "yyyy-MM-dd", CultureInfo.InvariantCulture, DateTimeStyles.None, out var day))
        {
            return BadRequest();
        }

        var result = await _approvals.SubmitAsync(User.FindFirstValue(ClaimTypes.NameIdentifier), day, User, HttpContext.RequestAborted);

        if (result.Succeeded)
        {
            await _notifier.SuccessAsync(result.Approval.Status == TimeApprovalStatus.Submitted
                ? H["Your time is submitted for approval. It is locked until it is approved or you recall it."]
                : H["Your time is approved."]);
        }
        else
        {
            foreach (var error in result.Errors)
            {
                await _notifier.ErrorAsync(H["{0}", error]);
            }
        }

        return RedirectToAction(nameof(Week), new { date });
    }

    /// <summary>
    /// Lists the time approvals the person may see.
    /// </summary>
    [Admin("time/approvals", "TimeTrackerApprovals")]
    public async Task<IActionResult> Index(TimeApprovalsIndexViewModel model, PagerParameters pagerParameters, [FromServices] IOptions<PagerOptions> pagerOptions, [FromServices] IShapeFactory shapeFactory)
    {
        if (await _access.GetScopeAsync(User, HttpContext.RequestAborted) is not { } scope)
        {
            return Forbid();
        }

        var pager = new Pager(pagerParameters, pagerOptions.Value);
        var query = _store.Query(scope);
        IReadOnlyList<TimeApproval> rows = [];
        var count = 0;

        if (query is not null)
        {
            if (!string.IsNullOrWhiteSpace(model.Q))
            {
                var q = model.Q.Trim();

                query = query.Where(index => index.UserName.Contains(q));
            }

            if (Enum.TryParse<TimeApprovalStatus>(model.Status, out var status))
            {
                var name = status.ToString();

                query = query.Where(index => index.Status == name);
            }

            count = await query.CountAsync(HttpContext.RequestAborted);
            rows = [.. await query.OrderByDescending(index => index.PeriodStart).ThenBy(index => index.UserName).Skip(pager.GetStartIndex()).Take(pager.PageSize).ListAsync(HttpContext.RequestAborted)];
        }

        SelectListItem[] statuses =
        [
            new SelectListItem(H["Any status"].Value, string.Empty),
            new SelectListItem(H["Open"].Value, nameof(TimeApprovalStatus.Open), model.Status == nameof(TimeApprovalStatus.Open)),
            new SelectListItem(H["Submitted"].Value, nameof(TimeApprovalStatus.Submitted), model.Status == nameof(TimeApprovalStatus.Submitted)),
            new SelectListItem(H["Approved"].Value, nameof(TimeApprovalStatus.Approved), model.Status == nameof(TimeApprovalStatus.Approved)),
            new SelectListItem(H["Posted"].Value, nameof(TimeApprovalStatus.Posted), model.Status == nameof(TimeApprovalStatus.Posted)),
            new SelectListItem(H["Sent back"].Value, nameof(TimeApprovalStatus.Rejected), model.Status == nameof(TimeApprovalStatus.Rejected)),
        ];
        model.List = new AdminListContext<TimeApproval>
        {
            Source = rows,
            ToolbarActions = await shapeFactory.CreateAdminListFiltersAsync(
                "TimeApprovals",
                "time-approvals-filter",
                new AdminListFilter("status", statuses, H["Filter by status"].Value, H["Status"].Value)),
            Pager = await shapeFactory.PagerAsync(pager, count),
        };

        return View(model);
    }

    /// <summary>
    /// Shows a time approval: its period's time by day and its history.
    /// </summary>
    [Admin("time/approvals/{id}", "TimeTrackerApprovalsDisplay")]
    public async Task<IActionResult> Display(string id)
    {
        if (await _approvals.FindByIdAsync(id, HttpContext.RequestAborted) is not { } approval)
        {
            return NotFound();
        }

        if (!await _access.CanViewAsync(User, approval, HttpContext.RequestAborted))
        {
            return Forbid();
        }

        var canManage = await _access.CanManageAsync(User, approval, HttpContext.RequestAborted);
        var own = string.Equals(approval.UserId, User.FindFirstValue(ClaimTypes.NameIdentifier), StringComparison.Ordinal);

        return View(new TimeApprovalDisplayViewModel
        {
            Approval = approval,
            Shape = await _displayManager.BuildDisplayAsync(approval, _updateModelAccessor.ModelUpdater, "DetailAdmin"),
            CanSubmit = own && approval.IsEditable && await _authorizationService.AuthorizeAsync(User, TimeTrackerPermissions.SubmitTime),
            CanRecall = (approval.Status == TimeApprovalStatus.Submitted && (own || canManage)) || (approval.Status is TimeApprovalStatus.Approved or TimeApprovalStatus.Posted && canManage),
            CanPost = canManage && approval.Status is TimeApprovalStatus.Approved or TimeApprovalStatus.Posted && _posting.Any(),
            RequestUrl = approval.Status == TimeApprovalStatus.Submitted && !string.IsNullOrEmpty(approval.ApprovalRequestId) ? Url.Content("~/Admin/approvals/decide/" + approval.ApprovalRequestId) : null,
        });
    }

    /// <summary>
    /// Recalls a time approval: back to open, its items withdrawn.
    /// </summary>
    [HttpPost]
    [Admin("time/approvals/{id}/recall", "TimeTrackerApprovalsRecall")]
    public async Task<IActionResult> Recall(string id, string reason)
    {
        if (await _approvals.FindByIdAsync(id, HttpContext.RequestAborted) is not { } approval)
        {
            return NotFound();
        }

        var own = string.Equals(approval.UserId, User.FindFirstValue(ClaimTypes.NameIdentifier), StringComparison.Ordinal);
        var allowed = approval.Status == TimeApprovalStatus.Submitted && own
            ? await _authorizationService.AuthorizeAsync(User, TimeTrackerPermissions.SubmitTime)
            : await _access.CanManageAsync(User, approval, HttpContext.RequestAborted);

        if (!allowed)
        {
            return Forbid();
        }

        var result = await _approvals.RecallAsync(id, User.Identity?.Name, reason, HttpContext.RequestAborted);

        if (result.Succeeded)
        {
            await _notifier.SuccessAsync(H["The period is open again: its time can be changed and submitted."]);
        }
        else
        {
            foreach (var error in result.Errors)
            {
                await _notifier.ErrorAsync(H["{0}", error]);
            }
        }

        return RedirectToAction(nameof(Display), new { id });
    }

    /// <summary>
    /// Posts an approved period again, such as after posting failed.
    /// </summary>
    [HttpPost]
    [Admin("time/approvals/{id}/post", "TimeTrackerApprovalsPost")]
    public async Task<IActionResult> Post(string id)
    {
        if (await _approvals.FindByIdAsync(id, HttpContext.RequestAborted) is not { } approval)
        {
            return NotFound();
        }

        if (!await _access.CanManageAsync(User, approval, HttpContext.RequestAborted))
        {
            return Forbid();
        }

        foreach (var posting in _posting)
        {
            var result = await posting.PostAsync(id, HttpContext.RequestAborted);

            foreach (var error in result.Errors)
            {
                await _notifier.ErrorAsync(H["{0}", error]);
            }

            if (result.Succeeded)
            {
                await _notifier.SuccessAsync(H["The period's billable time is posted."]);
            }
        }

        return RedirectToAction(nameof(Display), new { id });
    }
}
