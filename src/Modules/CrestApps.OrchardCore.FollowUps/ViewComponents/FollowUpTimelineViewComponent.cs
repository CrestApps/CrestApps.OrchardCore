using CrestApps.OrchardCore.FollowUps.Models;
using CrestApps.OrchardCore.FollowUps.Services;
using CrestApps.OrchardCore.FollowUps.ViewModels;
using CrestApps.OrchardCore.Parties.Services;
using CrestApps.OrchardCore.Records;
using Microsoft.AspNetCore.Authorization;
using Microsoft.AspNetCore.Mvc;
using OrchardCore.Modules;

namespace CrestApps.OrchardCore.FollowUps.ViewComponents;

/// <summary>
/// The follow-up timeline of a record: each follow-up about it with its steps, sent, skipped and still to come, and
/// pause, resume and cancel for who may manage follow-ups. Any record's admin page shows it by name, with no reference
/// to this module:
/// <c>@await Component.InvokeAsync("FollowUpTimeline", new { subject = "Kind:Id" })</c>.
/// It renders nothing for a reader without the View follow-ups permission, or for a record without follow-ups unless
/// <c>showEmpty</c> is set.
/// </summary>
public sealed class FollowUpTimelineViewComponent : ViewComponent
{
    private readonly IFollowUpService _followUps;
    private readonly FollowUpKindNames _kindNames;
    private readonly IPartyDirectory _parties;
    private readonly IAuthorizationService _authorizationService;
    private readonly ILocalClock _localClock;

    /// <summary>
    /// Initializes a new instance of the <see cref="FollowUpTimelineViewComponent"/> class.
    /// </summary>
    public FollowUpTimelineViewComponent(
        IFollowUpService followUps,
        FollowUpKindNames kindNames,
        IPartyDirectory parties,
        IAuthorizationService authorizationService,
        ILocalClock localClock)
    {
        _followUps = followUps;
        _kindNames = kindNames;
        _parties = parties;
        _authorizationService = authorizationService;
        _localClock = localClock;
    }

    /// <summary>
    /// Renders the timeline.
    /// </summary>
    /// <param name="subject">The record, as <c>Kind:Id</c>.</param>
    /// <param name="showEmpty">Whether to show the card when the record has no follow-ups.</param>
    /// <param name="returnUrl">The page to come back to after an action; the current page when empty.</param>
    /// <returns>The view, or nothing.</returns>
    public async Task<IViewComponentResult> InvokeAsync(string subject, bool showEmpty = false, string returnUrl = null)
    {
        if (!RecordRef.TryParse(subject, out var record) ||
            !await _authorizationService.AuthorizeAsync(UserClaimsPrincipal, FollowUpsPermissions.ViewFollowUps))
        {
            return Content(string.Empty);
        }

        var followUps = await _followUps.ListBySubjectAsync(record, HttpContext.RequestAborted);

        if (followUps.Count == 0 && !showEmpty)
        {
            return Content(string.Empty);
        }

        var model = new FollowUpTimelineViewModel
        {
            Subject = record,
            ShowEmpty = showEmpty,
            CanManage = await _authorizationService.AuthorizeAsync(UserClaimsPrincipal, FollowUpsPermissions.ManageFollowUps),
            ReturnUrl = string.IsNullOrEmpty(returnUrl) ? Request.PathBase + Request.Path + Request.QueryString : returnUrl,
        };

        foreach (var followUp in followUps)
        {
            var next = followUp.IsOpen ? followUp.GetNextStep() : null;
            var entry = new FollowUpTimelineEntry
            {
                FollowUp = followUp,
                KindName = _kindNames.Get(followUp.Kind),
                RecipientName = followUp.Recipient.IsEmpty ? null : await _parties.GetNameAsync(followUp.Recipient, HttpContext.RequestAborted),
                Anchor = await ToLocalAsync(followUp.AnchorUtc),
                Paused = followUp.PausedUtc is { } pausedUtc ? await ToLocalAsync(pausedUtc) : null,
                NextTry = followUp.State == FollowUpState.Active && followUp.AttemptCount > 0 ? await ToLocalAsync(followUp.NextAttemptUtc) : null,
            };

            foreach (var step in followUp.Steps.OrderBy(step => step.Number))
            {
                entry.Steps.Add(new FollowUpTimelineStep
                {
                    Step = step,
                    Due = await ToLocalAsync(step.DueUtc),
                    Completed = step.CompletedUtc is { } completedUtc ? await ToLocalAsync(completedUtc) : null,
                    IsNext = ReferenceEquals(step, next),
                });
            }

            model.Entries.Add(entry);
        }

        return View(model);
    }

    private Task<DateTimeOffset> ToLocalAsync(DateTime utc)
        => _localClock.ConvertToLocalAsync(new DateTimeOffset(DateTime.SpecifyKind(utc, DateTimeKind.Utc)));
}
