using CrestApps.OrchardCore.Calendars;
using CrestApps.OrchardCore.Tickets.Changes.Services;
using CrestApps.OrchardCore.Tickets.Changes.ViewModels;
using CrestApps.OrchardCore.Tickets.Models;
using Microsoft.AspNetCore.Authorization;
using Microsoft.AspNetCore.Http;
using Microsoft.Extensions.Localization;
using OrchardCore;
using OrchardCore.ContentManagement.Display.ContentDisplay;
using OrchardCore.ContentManagement.Display.Models;
using OrchardCore.DisplayManagement.Views;
using OrchardCore.Modules;

namespace CrestApps.OrchardCore.Tickets.Changes.Drivers;

/// <summary>
/// The change of a ticket: its Change panel on the ticket page (state, type, risk, planned window, approval, overlaps on
/// the same configuration items, and the moves the person may make), and its editor card (type, plans, window, risk
/// questionnaire and, for people who manage changes, whether it is a standard change template). Once a change is
/// submitted its type, plans, window and risk answers are what was approved and don't change; a standard change made
/// from a template runs the template's plan, so only its window is set while it is a draft.
/// </summary>
internal sealed class ChangePartDisplayDriver : ContentPartDisplayDriver<ChangePart>
{
    private readonly ChangeService _changes;
    private readonly ChangeOverlapService _overlaps;
    private readonly IAuthorizationService _authorizationService;
    private readonly IHttpContextAccessor _httpContextAccessor;
    private readonly ILocalClock _localClock;

    internal readonly IStringLocalizer S;

    public ChangePartDisplayDriver(
        ChangeService changes,
        ChangeOverlapService overlaps,
        IAuthorizationService authorizationService,
        IHttpContextAccessor httpContextAccessor,
        ILocalClock localClock,
        IStringLocalizer<ChangePartDisplayDriver> stringLocalizer)
    {
        _changes = changes;
        _overlaps = overlaps;
        _authorizationService = authorizationService;
        _httpContextAccessor = httpContextAccessor;
        _localClock = localClock;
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
            model.Moves = canManage && !part.IsTemplate
                ? [.. ChangeStateMachine.Transitions.Next(part.State).Where(state => ChangeStateMachine.CanMoveByHand(part, state))]
                : [];
            model.Overlaps = overlaps;
        }).Location(TicketsConstants.DisplayTypes.DetailAdmin, "Sidebar:0.5");
    }

    public override async Task<IDisplayResult> EditAsync(ChangePart part, BuildPartEditorContext context)
    {
        var settings = await _changes.GetRiskSettingsAsync();
        var canManage = _httpContextAccessor.HttpContext?.User is { } user && await _authorizationService.AuthorizeAsync(user, TicketsChangesPermissions.ManageChanges);

        return Initialize<ChangePartEditViewModel>("ChangePart_Edit", async model =>
        {
            model.Type = part.Type;
            model.TypeLocked = part.State != ChangeState.Draft;
            model.PlanLocked = IsPlanLocked(part);
            model.WindowLocked = IsWindowLocked(part);
            model.Impact = part.Impact;
            model.Reason = part.Reason;
            model.ImplementationPlan = part.ImplementationPlan;
            model.BackoutPlan = part.BackoutPlan;
            model.TestPlan = part.TestPlan;
            model.PlannedStart = await ToLocalAsync(part.PlannedStartUtc);
            model.PlannedEnd = await ToLocalAsync(part.PlannedEndUtc);
            model.IsTemplate = part.IsTemplate;
            model.CanManage = canManage;
            model.Questions = settings.Questions;
            model.Answers = new Dictionary<string, string>(part.RiskAnswers ?? [], StringComparer.OrdinalIgnoreCase);
        }).Location("Content:5");
    }

    public override async Task<IDisplayResult> UpdateAsync(ChangePart part, UpdatePartEditorContext context)
    {
        var model = new ChangePartEditViewModel();

        await context.Updater.TryUpdateModelAsync(model, Prefix);

        var canManage = _httpContextAccessor.HttpContext?.User is { } user && await _authorizationService.AuthorizeAsync(user, TicketsChangesPermissions.ManageChanges);

        // What was submitted is what is approved (or, for a standard change, what its template pre-approved): the plan
        // and the window are kept as they were from then on, read before the type changes.
        var planLocked = IsPlanLocked(part);
        var windowLocked = IsWindowLocked(part);

        // The type is chosen while the change is a draft; afterwards its approval and route depend on it.
        if (part.State == ChangeState.Draft)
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

        if (canManage && part.State == ChangeState.Draft)
        {
            part.IsTemplate = model.IsTemplate;
        }

        if (part.PlannedStartUtc is { } plannedStart && part.PlannedEndUtc is { } plannedEnd && plannedEnd <= plannedStart)
        {
            context.Updater.ModelState.AddModelError(Prefix + "." + nameof(model.PlannedEnd), S["The planned end must come after the planned start."]);
        }

        if (part.IsTemplate && part.Type != ChangeType.Standard)
        {
            context.Updater.ModelState.AddModelError(Prefix + "." + nameof(model.IsTemplate), S["Only a standard change is a template."]);
        }

        if (planLocked)
        {
            return await EditAsync(part, context);
        }

        var settings = await _changes.GetRiskSettingsAsync();

        part.RiskAnswers = new Dictionary<string, string>(StringComparer.OrdinalIgnoreCase);

        foreach (var question in settings.Questions)
        {
            if (model.Answers?.GetValueOrDefault(question.Key) is { Length: > 0 } answer && question.Choices.Contains(answer, StringComparer.Ordinal))
            {
                part.RiskAnswers[question.Key] = answer;
            }
        }

        return await EditAsync(part, context);
    }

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
