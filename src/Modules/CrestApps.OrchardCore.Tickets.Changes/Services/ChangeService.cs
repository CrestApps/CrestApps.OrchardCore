using System.Globalization;
using System.Security.Claims;
using CrestApps.Core.Services;
using CrestApps.OrchardCore.Approvals.Models;
using CrestApps.OrchardCore.Approvals.Services;
using CrestApps.OrchardCore.Tickets.Core.Services;
using CrestApps.OrchardCore.Tickets.Models;
using CrestApps.OrchardCore.Tickets.Services;
using Microsoft.Extensions.Localization;
using Microsoft.Extensions.Logging;
using OrchardCore.ContentManagement;
using OrchardCore.Modules;
using OrchardCore.Settings;

namespace CrestApps.OrchardCore.Tickets.Changes.Services;

/// <summary>
/// Moves changes through their life (<see cref="ChangeStateMachine"/>): submitting scores the risk questionnaire and
/// routes the change by its type (a normal change waits for its CAB, a standard change is scheduled at once, an
/// emergency change is implemented at once and approved after), the approval moves a waiting change, and every move
/// keeps the ticket's status in the state's category. It checks no permission; the caller does.
/// </summary>
public sealed class ChangeService
{
    private readonly ITicketService _tickets;
    private readonly ICatalog<TicketStatus> _statuses;
    private readonly IApprovalService _approvals;
    private readonly ISiteService _siteService;
    private readonly IContentManager _contentManager;
    private readonly IEnumerable<IChangeObserver> _observers;
    private readonly IClock _clock;
    private readonly ILogger _logger;

    internal readonly IStringLocalizer S;

    /// <summary>
    /// Initializes a new instance of the <see cref="ChangeService"/> class.
    /// </summary>
    public ChangeService(
        ITicketService tickets,
        ICatalog<TicketStatus> statuses,
        IApprovalService approvals,
        ISiteService siteService,
        IContentManager contentManager,
        IEnumerable<IChangeObserver> observers,
        IClock clock,
        ILogger<ChangeService> logger,
        IStringLocalizer<ChangeService> stringLocalizer)
    {
        _tickets = tickets;
        _statuses = statuses;
        _approvals = approvals;
        _siteService = siteService;
        _contentManager = contentManager;
        _observers = observers;
        _clock = clock;
        _logger = logger;
        S = stringLocalizer;
    }

    /// <summary>
    /// Gets the risk questionnaire, or the default one when the site has none.
    /// </summary>
    /// <returns>The questionnaire.</returns>
    public async Task<ChangeRiskSettings> GetRiskSettingsAsync()
    {
        var settings = await _siteService.GetSettingsAsync<ChangeRiskSettings>();

        return settings?.Questions is { Count: > 0 } ? settings : ChangeRiskSettings.CreateDefault();
    }

    /// <summary>
    /// Moves a change to a state a person may move it to: submits a draft (<see cref="ChangeState.Assessment"/>),
    /// schedules an approved change, starts, completes, backs out, reviews or closes it.
    /// </summary>
    /// <param name="ticketId">The change's ticket.</param>
    /// <param name="target">The state.</param>
    /// <param name="user">Who moves it, or <see langword="null"/> for a workflow.</param>
    /// <param name="cancellationToken">A token to cancel the work.</param>
    /// <returns>The change, or why it didn't move.</returns>
    public async Task<ChangeResult> MoveAsync(string ticketId, ChangeState target, ClaimsPrincipal user, CancellationToken cancellationToken = default)
    {
        if (await _tickets.GetAsync(ticketId) is not { } ticket || !ticket.TryGet<ChangePart>(out var current))
        {
            return Refuse(S["The change doesn't exist."]);
        }

        if (current.IsTemplate)
        {
            return Refuse(S["A standard change template is used to make changes; it doesn't move itself."]);
        }

        if (!ChangeStateMachine.CanMoveByHand(current, target))
        {
            return Refuse(S["A change in {0} can't move to {1}.", current.State, target]);
        }

        if (target == ChangeState.Assessment)
        {
            return await SubmitAsync(ticket, user, cancellationToken);
        }

        var now = _clock.UtcNow;

        return await ApplyAsync(ticketId, Actor(user), part =>
        {
            // Checked again on the change as stored, under the ticket's lock: someone may have moved it meanwhile.
            if (!ChangeStateMachine.CanMoveByHand(part, target))
            {
                return S["A change in {0} can't move to {1}.", part.State, target];
            }

            switch (target)
            {
                case ChangeState.Scheduled when part.PlannedStartUtc is null || part.PlannedEndUtc is null:
                    return S["Set the change's planned start and end before scheduling it."];
                case ChangeState.Implementing:
                    part.ActualStartUtc ??= now;
                    break;
                case ChangeState.Implemented or ChangeState.BackedOut:
                    part.ActualEndUtc = now;
                    break;
                case ChangeState.Closed when part.Type == ChangeType.Emergency && part.ApprovalOutcome == ChangeApprovalOutcome.Pending:
                    return S["An emergency change is closed once its approval after implementation is decided."];
            }

            part.State = target;

            return null;
        }, cancellationToken);
    }

    /// <summary>
    /// Records the CAB's decision: a waiting change is approved or rejected; an emergency change, already implemented,
    /// keeps the decision for its review.
    /// </summary>
    /// <param name="ticketId">The change's ticket.</param>
    /// <param name="approved">Whether every stage approved.</param>
    /// <param name="cancellationToken">A token to cancel the work.</param>
    /// <returns>The change, or why it didn't change.</returns>
    public Task<ChangeResult> ApprovalDecidedAsync(string ticketId, bool approved, CancellationToken cancellationToken = default)
        => ApplyAsync(ticketId, TicketActor.Site, part =>
        {
            if (part.ApprovalOutcome != ChangeApprovalOutcome.Pending)
            {
                return S["The change doesn't wait for an approval."];
            }

            part.ApprovalOutcome = approved ? ChangeApprovalOutcome.Approved : ChangeApprovalOutcome.Rejected;

            if (part.State == ChangeState.AwaitingApproval)
            {
                part.State = approved ? ChangeState.Approved : ChangeState.Rejected;
            }

            return null;
        }, cancellationToken);

    /// <summary>
    /// Makes a standard change from a template: a new draft of the template's ticket type, desk, plans and risk
    /// answers, pre-approved, so submitting it schedules it.
    /// </summary>
    /// <param name="templateId">The template's ticket.</param>
    /// <param name="user">Who makes it.</param>
    /// <param name="cancellationToken">A token to cancel the work.</param>
    /// <returns>The new change, or why it wasn't made.</returns>
    public async Task<ChangeResult> CreateFromTemplateAsync(string templateId, ClaimsPrincipal user, CancellationToken cancellationToken = default)
    {
        if (await _tickets.GetAsync(templateId) is not { } template
            || !template.TryGet<ChangePart>(out var source)
            || !source.IsTemplate
            || source.Type != ChangeType.Standard)
        {
            return Refuse(S["Choose a standard change template."]);
        }

        var ticketPart = template.GetOrCreate<TicketPart>();
        var item = await _contentManager.NewAsync(template.ContentType);

        item.Apply(new ChangePart
        {
            Type = ChangeType.Standard,
            TemplateId = template.ContentItemId,
            Impact = source.Impact,
            Reason = source.Reason,
            ImplementationPlan = source.ImplementationPlan,
            BackoutPlan = source.BackoutPlan,
            TestPlan = source.TestPlan,
            RiskAnswers = new Dictionary<string, string>(source.RiskAnswers ?? [], StringComparer.OrdinalIgnoreCase),
        });

        var actor = Actor(user);
        var result = await _tickets.CreateAsync(new TicketCreateRequest
        {
            Ticket = item,
            ContentType = template.ContentType,
            Subject = template.DisplayText,
            Body = string.IsNullOrWhiteSpace(source.Reason) ? S["A standard change from the template {0}.", ticketPart.Number].Value : source.Reason,
            DeskId = ticketPart.DeskId,
            TeamId = ticketPart.TeamId,
            Channel = TicketsConstants.Channels.Agent,
            CreatedBy = actor.Party,
        }, cancellationToken);

        return result.Succeeded ? new ChangeResult { Ticket = result.Ticket } : new ChangeResult { Errors = result.Errors };
    }

    private async Task<ChangeResult> SubmitAsync(ContentItem ticket, ClaimsPrincipal user, CancellationToken cancellationToken)
    {
        var part = ticket.GetOrCreate<ChangePart>();

        if (part.Type == ChangeType.Standard && string.IsNullOrEmpty(part.TemplateId))
        {
            return Refuse(S["A standard change is made from a standard change template."]);
        }

        // A standard change skips approval because its template's plan was approved: it runs that plan as it is.
        ChangePart template = null;

        if (part.Type == ChangeType.Standard
            && (await _tickets.GetAsync(part.TemplateId) is not { } templateItem
                || !templateItem.TryGet(out template)
                || !template.IsTemplate
                || template.Type != ChangeType.Standard))
        {
            return Refuse(S["The standard change template this change was made from no longer exists. Make it a normal change instead."]);
        }

        var settings = await GetRiskSettingsAsync();
        var (score, risk) = ChangeRiskCalculator.Calculate(settings, part.RiskAnswers ?? []);
        var actor = Actor(user);
        var next = ChangeStateMachine.AfterAssessment(part.Type);
        var now = _clock.UtcNow;

        // The risk is scored and the change assessed first, so the approval policy is chosen by its type and risk.
        var assessed = await ApplyAsync(ticket.ContentItemId, actor, change =>
        {
            // On the change as stored, under the ticket's lock: submitted once, with what is submitted checked here.
            if (change.State != ChangeState.Draft)
            {
                return S["The change was already submitted."];
            }

            if (change.Type != part.Type)
            {
                return S["The change's type changed meanwhile. Reload it and submit again."];
            }

            // Its plan and window are what is approved, and they don't change once it is submitted: a change that will be
            // scheduled has its window set first.
            if (change.Type != ChangeType.Emergency && (change.PlannedStartUtc is null || change.PlannedEndUtc is null))
            {
                return S["Set the change's planned start and end before submitting it."];
            }

            if (template is not null && !SamePlan(change, template))
            {
                return S["A standard change runs its template's plan as it is. Make it a normal change to change the plan."];
            }

            change.RiskScore = score;
            change.Risk = risk;
            change.SubmittedUtc = now;
            change.State = ChangeState.Assessment;

            return null;
        }, cancellationToken);

        if (!assessed.Succeeded || next == ChangeState.Scheduled)
        {
            return assessed.Succeeded ? await ApplyAsync(ticket.ContentItemId, actor, change => { change.State = next; return null; }, cancellationToken) : assessed;
        }

        var request = await _approvals.RequestAsync(new ApprovalSubmission
        {
            SubjectKind = TicketsCmdbConstants.Changes.ApprovalType,
            SubjectId = ticket.ContentItemId,
            Title = S["Change {0}: {1}", ticket.GetOrCreate<TicketPart>().Number, ticket.DisplayText].Value,
            SubjectVersion = string.Create(CultureInfo.InvariantCulture, $"{part.Type}:{risk}:{now.Ticks}"),
        }, user, cancellationToken);

        if (!request.Succeeded)
        {
            // Without a policy that approves it, the change goes back to draft and says why.
            await ApplyAsync(ticket.ContentItemId, actor, change => { change.State = ChangeState.Draft; return null; }, cancellationToken);

            return new ChangeResult { Errors = request.Errors };
        }

        return await ApplyAsync(ticket.ContentItemId, actor, change =>
        {
            change.ApprovalRequestId = request.Request.ItemId;
            change.CabPolicyId = request.Request.PolicyId;
            change.ApprovalOutcome = ChangeApprovalOutcome.Pending;
            change.State = next;

            if (next == ChangeState.Implementing)
            {
                change.ActualStartUtc ??= now;
            }

            return null;
        }, cancellationToken);
    }

    // Changes the change's part under the ticket's lock, then moves the ticket's status to the state's category and tells
    // the observers.
    private async Task<ChangeResult> ApplyAsync(string ticketId, TicketActor actor, Func<ChangePart, string> change, CancellationToken cancellationToken)
    {
        string refusal = null;
        var from = ChangeState.Draft;
        var to = ChangeState.Draft;

        var edited = await _tickets.EditAsync(ticketId, item =>
        {
            var part = item.GetOrCreate<ChangePart>();

            from = part.State;
            refusal = change(part);

            if (refusal is not null)
            {
                return Task.FromResult(false);
            }

            to = part.State;
            item.Apply(part);

            return Task.FromResult(true);
        }, actor, cancellationToken);

        if (refusal is not null)
        {
            return Refuse(refusal);
        }

        if (!edited.Succeeded)
        {
            return new ChangeResult { Errors = edited.Errors };
        }

        var ticket = edited.Ticket;

        if (from != to)
        {
            ticket = await MoveStatusAsync(ticket, to, actor, cancellationToken);

            foreach (var observer in _observers)
            {
                try
                {
                    await observer.StateChangedAsync(ticket, from, to, cancellationToken);
                }
                catch (Exception exception) when (exception is not OperationCanceledException)
                {
                    _logger.LogError(exception, "A change observer failed after a change moved to {State}.", to);
                }
            }
        }

        return new ChangeResult { Ticket = ticket };
    }

    private async Task<ContentItem> MoveStatusAsync(ContentItem ticket, ChangeState state, TicketActor actor, CancellationToken cancellationToken)
    {
        var category = ChangeStateMachine.CategoryOf(state);

        if (ticket.GetOrCreate<TicketPart>().StatusCategory == category)
        {
            return ticket;
        }

        if (TicketLifecycle.FirstOf(await _statuses.GetAllAsync(cancellationToken), category) is not { } status)
        {
            _logger.LogWarning("No ticket status of the category {Category} exists, so the change's ticket keeps its status.", category);

            return ticket;
        }

        var result = await _tickets.UpdateAsync(ticket.ContentItemId, new TicketUpdate { StatusId = status.ItemId, Reason = S["The change is {0}.", state].Value }, actor, cancellationToken);

        return result.Succeeded ? result.Ticket : ticket;
    }

    private static bool SamePlan(ChangePart change, ChangePart template)
        => string.Equals(change.Impact, template.Impact, StringComparison.Ordinal)
            && string.Equals(change.Reason, template.Reason, StringComparison.Ordinal)
            && string.Equals(change.ImplementationPlan, template.ImplementationPlan, StringComparison.Ordinal)
            && string.Equals(change.BackoutPlan, template.BackoutPlan, StringComparison.Ordinal)
            && string.Equals(change.TestPlan, template.TestPlan, StringComparison.Ordinal)
            && (change.RiskAnswers ?? []).Count == (template.RiskAnswers ?? []).Count
            && (change.RiskAnswers ?? []).All(answer => template.RiskAnswers.TryGetValue(answer.Key, out var value) && string.Equals(value, answer.Value, StringComparison.Ordinal));

    private static TicketActor Actor(ClaimsPrincipal user)
        => user?.FindFirstValue(ClaimTypes.NameIdentifier) is { Length: > 0 } userId ? TicketActor.User(userId, user.Identity?.Name) : TicketActor.Site;

    private static ChangeResult Refuse(string reason)
        => new() { Errors = [reason] };
}

/// <summary>
/// What a change move did: the change's ticket, or why it was refused.
/// </summary>
public sealed class ChangeResult
{
    /// <summary>
    /// Gets the change's ticket.
    /// </summary>
    public ContentItem Ticket { get; init; }

    /// <summary>
    /// Gets why the move was refused.
    /// </summary>
    public IReadOnlyList<string> Errors { get; init; } = [];

    /// <summary>
    /// Gets whether the move was made.
    /// </summary>
    public bool Succeeded => Errors.Count == 0;
}

/// <summary>
/// Hears that a change moved to another state, after the ticket is saved: workflows and the change calendar.
/// </summary>
public interface IChangeObserver
{
    /// <summary>
    /// Called after a change moved.
    /// </summary>
    /// <param name="ticket">The change's ticket.</param>
    /// <param name="from">The state it left.</param>
    /// <param name="to">The state it is in.</param>
    /// <param name="cancellationToken">A token to cancel the work.</param>
    /// <returns>A task.</returns>
    Task StateChangedAsync(ContentItem ticket, ChangeState from, ChangeState to, CancellationToken cancellationToken = default);
}
