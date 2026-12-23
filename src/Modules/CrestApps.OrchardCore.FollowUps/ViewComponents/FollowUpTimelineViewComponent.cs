using CrestApps.OrchardCore.FollowUps.Core.Services;
using CrestApps.OrchardCore.FollowUps.Models;
using CrestApps.OrchardCore.FollowUps.Services;
using CrestApps.OrchardCore.FollowUps.ViewModels;
using CrestApps.OrchardCore.Records;
using Microsoft.AspNetCore.Mvc;
using OrchardCore.Modules;

namespace CrestApps.OrchardCore.FollowUps.ViewComponents;

/// <summary>
/// The follow-up timeline of a record: each follow-up about it with its steps, sent, skipped and still to come, and
/// pause, resume and cancel for who may manage follow-ups. Of a deleted record they see the steps, and may cancel. Any record's admin page shows it by name, with no reference
/// to this module:
/// <c>@await Component.InvokeAsync("FollowUpTimeline", new { subject = "Kind:Id" })</c>.
/// It renders nothing for a reader without the View follow-ups permission or who may not see the record, or for a record
/// without follow-ups unless <c>showEmpty</c> is set.
/// </summary>
public sealed class FollowUpTimelineViewComponent : ViewComponent
{
    private readonly IFollowUpService _followUps;
    private readonly FollowUpKindNames _kindNames;
    private readonly FollowUpRecipientNames _recipientNames;
    private readonly FollowUpUserNames _userNames;
    private readonly FollowUpAccess _access;
    private readonly FollowUpRecords _records;
    private readonly IFollowUpKindCatalog _kinds;
    private readonly FollowUpSendWindowService _sendWindows;
    private readonly FollowUpSenders _senders;
    private readonly ILocalClock _localClock;
    private readonly IClock _clock;

    /// <summary>
    /// Initializes a new instance of the <see cref="FollowUpTimelineViewComponent"/> class.
    /// </summary>
    public FollowUpTimelineViewComponent(
        IFollowUpService followUps,
        FollowUpKindNames kindNames,
        FollowUpRecipientNames recipientNames,
        FollowUpUserNames userNames,
        FollowUpAccess access,
        FollowUpRecords records,
        IFollowUpKindCatalog kinds,
        FollowUpSendWindowService sendWindows,
        FollowUpSenders senders,
        ILocalClock localClock,
        IClock clock)
    {
        _followUps = followUps;
        _kindNames = kindNames;
        _recipientNames = recipientNames;
        _userNames = userNames;
        _access = access;
        _records = records;
        _kinds = kinds;
        _sendWindows = sendWindows;
        _senders = senders;
        _localClock = localClock;
        _clock = clock;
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
            !await _access.CanViewAsync(UserClaimsPrincipal, record, HttpContext.RequestAborted))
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
            CanManage = await _access.CanManageAsync(UserClaimsPrincipal, record, HttpContext.RequestAborted),
            CanCancel = await _access.CanCancelAsync(UserClaimsPrincipal, record, HttpContext.RequestAborted),
            RecordDeleted = await _records.IsDeletedAsync(record, HttpContext.RequestAborted),
            ReturnUrl = string.IsNullOrEmpty(returnUrl) ? Request.PathBase + Request.Path + Request.QueryString : returnUrl,
        };

        var held = new Dictionary<string, (bool NothingSends, bool NeverOpen)>(StringComparer.OrdinalIgnoreCase);

        foreach (var followUp in followUps)
        {
            var waits = followUp.State == FollowUpState.Active;

            if (waits && !held.ContainsKey(followUp.Kind))
            {
                held[followUp.Kind] = await WhatHoldsAsync(followUp.Kind);
            }

            var next = followUp.IsOpen ? followUp.GetNextStep() : null;
            var entry = new FollowUpTimelineEntry
            {
                FollowUp = followUp,
                KindName = _kindNames.Get(followUp.Kind),
                RecipientName = model.RecordDeleted ? null : await _recipientNames.GetAsync(followUp.Recipient, HttpContext.RequestAborted),
                Anchor = await ToLocalAsync(followUp.AnchorUtc),
                ScheduledByName = await _userNames.GetAsync(followUp.CreatedBy, HttpContext.RequestAborted),
                ChangedByName = await _userNames.GetAsync(followUp.StateChangedBy, HttpContext.RequestAborted),
                NothingSends = waits && held[followUp.Kind].NothingSends,
                NeverOpen = waits && held[followUp.Kind].NeverOpen,
                Paused = followUp.PausedUtc is { } pausedUtc ? await ToLocalAsync(pausedUtc) : null,
                Closed = followUp.ClosedUtc is { } closedUtc ? await ToLocalAsync(closedUtc) : null,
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

    // Why the steps of a kind can't go out: nothing sends them, or the send window never opens. The steps of a kind that is
    // turned off don't wait, they are skipped.
    private async Task<(bool NothingSends, bool NeverOpen)> WhatHoldsAsync(string kindName)
    {
        if (_kinds.Find(kindName) is not { } kind)
        {
            return (true, false);
        }

        if (await _kinds.GetSettingsAsync(kind.Name, HttpContext.RequestAborted) is not { Enabled: true } settings)
        {
            return (false, false);
        }

        return !_senders.CanSend(kind)
            ? (true, false)
            : (false, await _sendWindows.NextOpenUtcAsync(_clock.UtcNow, settings.SendWindow, await _sendWindows.GetTimeZoneIdAsync(), HttpContext.RequestAborted) is null);
    }

    private Task<DateTimeOffset> ToLocalAsync(DateTime utc)
        => _localClock.ConvertToLocalAsync(new DateTimeOffset(DateTime.SpecifyKind(utc, DateTimeKind.Utc)));
}
