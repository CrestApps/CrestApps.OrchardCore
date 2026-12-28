using System.Security.Claims;
using CrestApps.OrchardCore.Calendars;
using CrestApps.OrchardCore.Tickets.Changes.Services;
using CrestApps.OrchardCore.Tickets.Changes.ViewModels;
using CrestApps.OrchardCore.Tickets.Models;
using Microsoft.AspNetCore.Authorization;
using Microsoft.AspNetCore.Http;
using Microsoft.AspNetCore.Mvc.Localization;
using Microsoft.Extensions.Localization;
using OrchardCore;
using OrchardCore.ContentManagement.Display.ContentDisplay;
using OrchardCore.ContentManagement.Display.Models;
using OrchardCore.DisplayManagement.Notify;
using OrchardCore.DisplayManagement.Views;
using OrchardCore.Modules;

namespace CrestApps.OrchardCore.Tickets.Changes.Drivers;

/// <summary>
/// The change of a ticket: its Change panel on the ticket page (state, type, risk, planned window, approval, overlaps on
/// the same configuration items, and the moves the person may make), and its editor card (type, plans, window, risk
/// questionnaire and whether it is a standard change template). Once a change is submitted its type, plans, window and
/// risk answers are what was approved and don't change; a standard change made from a template runs the template's plan,
/// so only its window is set while it is a draft. A draft is made a template by someone who may approve changes and
/// didn't write its plan; only people who manage changes edit a template's plan, and then it is no longer one.
/// </summary>
internal sealed class ChangePartDisplayDriver : ContentPartDisplayDriver<ChangePart>
{
    private readonly ChangeService _changes;
    private readonly ChangeOverlapService _overlaps;
    private readonly IAuthorizationService _authorizationService;
    private readonly IHttpContextAccessor _httpContextAccessor;
    private readonly ILocalClock _localClock;
    private readonly INotifier _notifier;

    internal readonly IHtmlLocalizer H;
    internal readonly IStringLocalizer S;

    public ChangePartDisplayDriver(
        ChangeService changes,
        ChangeOverlapService overlaps,
        IAuthorizationService authorizationService,
        IHttpContextAccessor httpContextAccessor,
        ILocalClock localClock,
        INotifier notifier,
        IHtmlLocalizer<ChangePartDisplayDriver> htmlLocalizer,
        IStringLocalizer<ChangePartDisplayDriver> stringLocalizer)
    {
        _changes = changes;
        _overlaps = overlaps;
        _authorizationService = authorizationService;
        _httpContextAccessor = httpContextAccessor;
        _localClock = localClock;
        _notifier = notifier;
        H = htmlLocalizer;
        S = stringLocalizer;
    }

    public override async Task<IDisplayResult> DisplayAsync(ChangePart part, BuildPartDisplayContext context)
    {
        var user = _httpContextAccessor.HttpContext?.User;

        if (context.DisplayType != TicketsConstants.DisplayTypes.DetailAdmin || user is null)
        {
            return null;
        }

        var cancellationToken = _httpContextAccessor.HttpContext.RequestAborted;
        var canManage = await _authorizationService.AuthorizeAsync(user, TicketsChangesPermissions.ManageChanges);
        var overlaps = await _overlaps.FindAsync(part.ContentItem, cancellationToken);

        return Initialize<ChangePanelViewModel>("ChangePart_Panel", model =>
        {
            model.TicketId = part.ContentItem.ContentItemId;
            model.Part = part;
            model.CanManage = canManage;
            model.CanMakeTemplate = canManage && !part.IsTemplate && part.ApprovalOutcome == ChangeApprovalOutcome.Approved && !string.IsNullOrEmpty(part.ApprovalRequestId);
            model.Moves = canManage && !part.IsTemplate
                ? [.. ChangeStateMachine.Transitions.Next(part.State).Where(state => ChangeStateMachine.CanMoveByHand(part, state))]
                : [];
            model.Overlaps = overlaps;
        }).Location(TicketsConstants.DisplayTypes.DetailAdmin, "Sidebar:0.5");
    }

    public override async Task<IDisplayResult> EditAsync(ChangePart part, BuildPartEditorContext context)
    {
        var settings = await _changes.GetRiskSettingsAsync();
        var (canManage, canApprove) = await AuthorizeAsync();
        var templateLocked = part.IsTemplate && !canManage;

        return Initialize<ChangePartEditViewModel>("ChangePart_Edit", async model =>
        {
            model.Type = part.Type;
            model.Submitted = part.State != ChangeState.Draft;
            model.TypeLocked = model.Submitted || templateLocked;
            model.PlanLocked = IsPlanLocked(part) || templateLocked;
            model.WindowLocked = IsWindowLocked(part);
            model.Impact = part.Impact;
            model.Reason = part.Reason;
            model.ImplementationPlan = part.ImplementationPlan;
            model.BackoutPlan = part.BackoutPlan;
            model.TestPlan = part.TestPlan;
            model.PlannedStart = await ToLocalAsync(part.PlannedStartUtc);
            model.PlannedEnd = await ToLocalAsync(part.PlannedEndUtc);
            model.IsTemplate = part.IsTemplate;
            model.ShowTemplate = !model.Submitted && (canManage || canApprove);
            model.CanChangeTemplate = model.ShowTemplate && (part.IsTemplate || (canApprove && ChangeService.CanApproveAsTemplate(part, User)));
            model.Questions = settings.Questions;
            model.Answers = new Dictionary<string, string>(part.RiskAnswers ?? [], StringComparer.OrdinalIgnoreCase);
        }).Location("Content:5");
    }

    public override async Task<IDisplayResult> UpdateAsync(ChangePart part, UpdatePartEditorContext context)
    {
        var model = new ChangePartEditViewModel();

        await context.Updater.TryUpdateModelAsync(model, Prefix);

        var (canManage, canApprove) = await AuthorizeAsync();
        var plan = ChangePlan.VersionOf(part);

        // A template's type and plan are what was approved: only people who manage changes change them.
        var templateLocked = part.IsTemplate && !canManage;

        // What was submitted is what is approved (or, for a standard change, what its template pre-approved): the plan
        // and the window are kept as they were from then on, read before the type changes.
        var planLocked = IsPlanLocked(part) || templateLocked;
        var windowLocked = IsWindowLocked(part);

        // The type is chosen while the change is a draft; afterwards its approval and route depend on it.
        if (part.State == ChangeState.Draft && !templateLocked)
        {
            part.Type = model.Type;
        }

        if (!planLocked)
        {
            part.Impact = Blank(model.Impact);
            part.Reason = Blank(model.Reason);
            part.ImplementationPlan = Blank(model.ImplementationPlan);
            part.BackoutPlan = Blank(model.BackoutPlan);
            part.TestPlan = Blank(model.TestPlan);
        }

        if (!windowLocked)
        {
            part.PlannedStartUtc = model.PlannedStart is { } start ? await _localClock.ToUtcLenientAsync(start) : null;
            part.PlannedEndUtc = model.PlannedEnd is { } end ? await _localClock.ToUtcLenientAsync(end) : null;
        }

        if (part.PlannedStartUtc is { } plannedStart && part.PlannedEndUtc is { } plannedEnd && plannedEnd <= plannedStart)
        {
            context.Updater.ModelState.AddModelError(Prefix + "." + nameof(model.PlannedEnd), S["The planned end must come after the planned start."]);
        }

        if (!planLocked)
        {
            var settings = await _changes.GetRiskSettingsAsync();

            part.RiskAnswers = new Dictionary<string, string>(StringComparer.OrdinalIgnoreCase);

            foreach (var question in settings.Questions)
            {
                if (model.Answers?.GetValueOrDefault(question.Key) is { Length: > 0 } answer && question.Choices.Contains(answer, StringComparer.Ordinal))
                {
                    part.RiskAnswers[question.Key] = answer;
                }
            }
        }

        if (part.State == ChangeState.Draft)
        {
            await UpdateTemplateAsync(part, model, planChanged: !string.Equals(plan, ChangePlan.VersionOf(part), StringComparison.Ordinal), canManage, canApprove, context);
        }

        return await EditAsync(part, context);
    }

    // Applies the template switch, after the plan was read: whoever changed the plan in this save wrote it too.
    private async Task UpdateTemplateAsync(ChangePart part, ChangePartEditViewModel model, bool planChanged, bool canManage, bool canApprove, UpdatePartEditorContext context)
    {
        if (part.IsTemplate)
        {
            // Someone who may not change the switch doesn't post it, which must not turn it off.
            if (!model.IsTemplate && (canManage || canApprove))
            {
                part.IsTemplate = false;
            }
            else if (part.Type != ChangeType.Standard)
            {
                context.Updater.ModelState.AddModelError(Prefix + "." + nameof(model.IsTemplate), S["Only a standard change is a template."]);
            }
            else if (planChanged)
            {
                part.IsTemplate = false;

                if (context.Updater.ModelState.IsValid)
                {
                    await _notifier.WarningAsync(H["The plan changed, so this is no longer a standard change template. Someone else who may approve changes can make it one again."]);
                }
            }

            return;
        }

        if (!model.IsTemplate)
        {
            return;
        }

        if (part.Type != ChangeType.Standard)
        {
            context.Updater.ModelState.AddModelError(Prefix + "." + nameof(model.IsTemplate), S["Only a standard change is a template."]);
        }
        else if (!canApprove || planChanged || !ChangeService.CanApproveAsTemplate(part, User))
        {
            context.Updater.ModelState.AddModelError(Prefix + "." + nameof(model.IsTemplate), S["Someone who may approve changes and didn't write any of the plan makes it a template."]);
        }
        else
        {
            _changes.ApproveAsTemplate(part, User);
        }
    }

    private ClaimsPrincipal User
        => _httpContextAccessor.HttpContext?.User;

    private async Task<(bool CanManage, bool CanApprove)> AuthorizeAsync()
        => User is { } user
            ? (await _authorizationService.AuthorizeAsync(user, TicketsChangesPermissions.ManageChanges), await _authorizationService.AuthorizeAsync(user, TicketsChangesPermissions.ApproveChanges))
            : (false, false);

    // A template keeps its plan editable; a change made from one runs the template's plan.
    private static bool IsPlanLocked(ChangePart part)
        => part.State != ChangeState.Draft || (!part.IsTemplate && part.Type == ChangeType.Standard && !string.IsNullOrEmpty(part.TemplateId));

    private static bool IsWindowLocked(ChangePart part)
        => part.State != ChangeState.Draft;

    private async Task<DateTime?> ToLocalAsync(DateTime? utc)
        => utc is { } value ? (await _localClock.ConvertToLocalAsync(new DateTimeOffset(DateTime.SpecifyKind(value, DateTimeKind.Utc)))).DateTime : null;

    private static string Blank(string value)
        => string.IsNullOrWhiteSpace(value) ? null : value.Trim();
}
