using System.Security.Claims;
using CrestApps.OrchardCore.FollowUps.Core.Services;
using CrestApps.OrchardCore.FollowUps.Models;
using CrestApps.OrchardCore.FollowUps.Services;
using CrestApps.OrchardCore.FollowUps.ViewModels;
using CrestApps.OrchardCore.Records;
using Microsoft.AspNetCore.Authorization;
using Microsoft.AspNetCore.Mvc;
using Microsoft.AspNetCore.Mvc.Localization;
using Microsoft.AspNetCore.Mvc.Rendering;
using Microsoft.AspNetCore.Routing;
using Microsoft.Extensions.Localization;
using Microsoft.Extensions.Options;
using OrchardCore;
using OrchardCore.Admin;
using OrchardCore.DisplayManagement;
using OrchardCore.DisplayManagement.Notify;
using OrchardCore.Modules;
using OrchardCore.Navigation;

namespace CrestApps.OrchardCore.FollowUps.Controllers;

/// <summary>
/// Content &gt; Follow-ups: the list of follow-ups, the follow-up timeline of a record, and pause, resume and cancel.
/// </summary>
[Admin]
public sealed class FollowUpsController : Controller
{
    private readonly IFollowUpService _followUps;
    private readonly FollowUpListService _list;
    private readonly IFollowUpKindCatalog _kinds;
    private readonly FollowUpKindNames _kindNames;
    private readonly IRecordDirectory _records;
    private readonly IAuthorizationService _authorizationService;
    private readonly FollowUpAccess _access;
    private readonly INotifier _notifier;
    private readonly ILocalClock _localClock;
    private readonly IClock _clock;

    internal readonly IHtmlLocalizer H;
    internal readonly IStringLocalizer S;

    /// <summary>
    /// Initializes a new instance of the <see cref="FollowUpsController"/> class.
    /// </summary>
    public FollowUpsController(
        IFollowUpService followUps,
        FollowUpListService list,
        IFollowUpKindCatalog kinds,
        FollowUpKindNames kindNames,
        IRecordDirectory records,
        IAuthorizationService authorizationService,
        FollowUpAccess access,
        INotifier notifier,
        ILocalClock localClock,
        IClock clock,
        IHtmlLocalizer<FollowUpsController> htmlLocalizer,
        IStringLocalizer<FollowUpsController> stringLocalizer)
    {
        _followUps = followUps;
        _list = list;
        _kinds = kinds;
        _kindNames = kindNames;
        _records = records;
        _authorizationService = authorizationService;
        _access = access;
        _notifier = notifier;
        _localClock = localClock;
        _clock = clock;
        H = htmlLocalizer;
        S = stringLocalizer;
    }

    /// <summary>
    /// Lists follow-ups, open ones by when their next step is due.
    /// </summary>
    [Admin("follow-ups", "FollowUpsIndex")]
    public async Task<IActionResult> Index(
        FollowUpsIndexViewModel filter,
        PagerParameters pagerParameters,
        [FromServices] IOptions<PagerOptions> pagerOptions,
        [FromServices] IShapeFactory shapeFactory)
    {
        if (!await _authorizationService.AuthorizeAsync(User, FollowUpsPermissions.ViewFollowUps))
        {
            return Forbid();
        }

        var kinds = _kinds.List();

        filter.Kind = _kinds.Find(filter.Kind)?.Name;
        filter.State = filter.State switch
        {
            "All" => "All",
            _ when Enum.TryParse<FollowUpState>(filter.State, ignoreCase: true, out var state) => state.ToString(),
            _ => FollowUpListQuery.OpenState,
        };
        filter.Due = filter.Due is FollowUpsIndexViewModel.OverdueFilter or FollowUpsIndexViewModel.TodayFilter or FollowUpsIndexViewModel.WeekFilter
            ? filter.Due
            : null;

        var pager = new Pager(pagerParameters, pagerOptions.Value);
        var (count, items) = await _list.ListPageAsync(
            new FollowUpListQuery
            {
                Kind = filter.Kind,
                State = filter.State == "All" ? null : filter.State,
                DueBeforeUtc = await DueBeforeUtcAsync(filter.Due),
            },
            User,
            pager.GetStartIndex(),
            pager.PageSize,
            HttpContext.RequestAborted);

        foreach (var kind in kinds)
        {
            filter.KindNames[kind.Name] = _kindNames.Get(kind.Name);
        }

        filter.KindOptions = [new SelectListItem(S["All kinds"], string.Empty, string.IsNullOrEmpty(filter.Kind)), .. kinds
            .Select(kind => new SelectListItem(filter.KindNames[kind.Name], kind.Name, string.Equals(kind.Name, filter.Kind, StringComparison.OrdinalIgnoreCase)))
            .OrderBy(option => option.Text, StringComparer.CurrentCultureIgnoreCase)];

        var routeData = new RouteData();
        routeData.Values["Kind"] = filter.Kind;
        routeData.Values["State"] = filter.State;
        routeData.Values["Due"] = filter.Due;

        filter.List = new AdminListContext<FollowUp>
        {
            Source = items,
            Pager = (IShape)await shapeFactory.PagerAsync(pager, count, routeData),
        };

        return View(filter);
    }

    /// <summary>
    /// Shows the follow-up timeline of a follow-up's record.
    /// </summary>
    [Admin("follow-ups/{id}", "FollowUpsDisplay")]
    public async Task<IActionResult> Display(string id)
    {
        if (!await _authorizationService.AuthorizeAsync(User, FollowUpsPermissions.ViewFollowUps))
        {
            return Forbid();
        }

        // One about a record this reader may not see answers as if there were none.
        if (await _followUps.FindByIdAsync(id, HttpContext.RequestAborted) is not { } followUp ||
            !await _access.CanViewAsync(User, followUp.Subject, HttpContext.RequestAborted))
        {
            return NotFound();
        }

        var summary = await _records.GetSummaryAsync(followUp.Subject, HttpContext.RequestAborted);

        return View(new FollowUpDisplayViewModel
        {
            FollowUp = followUp,
            SubjectTitle = string.IsNullOrEmpty(summary?.Title) ? followUp.Subject.ToString() : summary.Title,
            SubjectUrl = summary?.AdminUrl,
        });
    }

    /// <summary>
    /// Pauses a follow-up: no step is sent until it is resumed.
    /// </summary>
    [HttpPost]
    [Admin("follow-ups/{id}/pause", "FollowUpsPause")]
    public Task<IActionResult> Pause(string id, string returnUrl)
        => ChangeAsync(id, returnUrl, _access.CanManageAsync, async followUp =>
        {
            if (await _followUps.PauseAsync(followUp, actor: UserId(), cancellationToken: HttpContext.RequestAborted))
            {
                await _notifier.SuccessAsync(H["The follow-up is paused."]);
            }
            else
            {
                await _notifier.WarningAsync(H["Only an active follow-up can be paused."]);
            }
        });

    /// <summary>
    /// Resumes a paused follow-up; its remaining steps move later by the time it was paused.
    /// </summary>
    [HttpPost]
    [Admin("follow-ups/{id}/resume", "FollowUpsResume")]
    public Task<IActionResult> Resume(string id, string returnUrl)
        => ChangeAsync(id, returnUrl, _access.CanManageAsync, async followUp =>
        {
            if (await _followUps.ResumeAsync(followUp, UserId(), HttpContext.RequestAborted))
            {
                await _notifier.SuccessAsync(H["The follow-up is resumed."]);
            }
            else
            {
                await _notifier.WarningAsync(H["Only a paused follow-up can be resumed."]);
            }
        });

    /// <summary>
    /// Cancels a follow-up: its remaining steps are never sent.
    /// </summary>
    [HttpPost]
    [Admin("follow-ups/{id}/cancel", "FollowUpsCancel")]
    public Task<IActionResult> Cancel(string id, string returnUrl)
        => ChangeAsync(id, returnUrl, _access.CanCancelAsync, async followUp =>
        {
            if (await _followUps.CancelAsync(followUp, actor: UserId(), cancellationToken: HttpContext.RequestAborted))
            {
                await _notifier.SuccessAsync(H["The follow-up is canceled."]);
            }
            else
            {
                await _notifier.WarningAsync(H["The follow-up has already ended."]);
            }
        });

    private async Task<IActionResult> ChangeAsync(string id, string returnUrl, Func<ClaimsPrincipal, RecordRef, CancellationToken, Task<bool>> isAllowed, Func<FollowUp, Task> change)
    {
        if (!await _authorizationService.AuthorizeAsync(User, FollowUpsPermissions.ManageFollowUps))
        {
            return Forbid();
        }

        if (await _followUps.FindByIdAsync(id, HttpContext.RequestAborted) is not { } followUp ||
            !await isAllowed(User, followUp.Subject, HttpContext.RequestAborted))
        {
            return NotFound();
        }

        await change(followUp);

        return !string.IsNullOrEmpty(returnUrl) && Url.IsLocalUrl(returnUrl)
            ? LocalRedirect(returnUrl)
            : RedirectToAction(nameof(Display), new { id });
    }

    // The latest time the next step may be due under the due filter, from the reader's day.
    private async Task<DateTime?> DueBeforeUtcAsync(string due)
    {
        if (string.IsNullOrEmpty(due))
        {
            return null;
        }

        if (due == FollowUpsIndexViewModel.OverdueFilter)
        {
            return _clock.UtcNow;
        }

        var localNow = await _localClock.GetLocalNowAsync();
        var endOfToday = new DateTimeOffset(localNow.Date.AddDays(1), localNow.Offset);

        return (due == FollowUpsIndexViewModel.WeekFilter ? endOfToday.AddDays(6) : endOfToday).UtcDateTime;
    }

    private string UserId()
        => User.FindFirstValue(ClaimTypes.NameIdentifier);
}
