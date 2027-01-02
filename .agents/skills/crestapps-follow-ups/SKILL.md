---
name: crestapps-follow-ups
description: How to follow up on a module's records on a schedule with the CrestApps Follow-ups building block (CrestApps.OrchardCore.FollowUps) instead of writing another reminder loop. Use when a module needs to remind, nudge or chase someone about a record after 2, 5 and 10 days, or before or after a date - an unsigned proposal, a payment setup that is missing, a renewal notice, an hours upsell; when adding a kind of follow-up; when a workflow should start or stop one; or when a record's admin page should show its follow-ups. Covers AddFollowUpKind, IFollowUpKindHandler and FollowUpStepResult, IFollowUpService (ScheduleAsync, PauseAsync, ResumeAsync, CancelAsync, CancelAllAsync, ListBySubjectAsync), FollowUpRequest, send windows, IFollowUpNoticeSender, IFollowUpObserver, the FollowUpTimeline view component, the Follow-up Due event and tasks, the send-once rule and its limit, settings recipes and tests.
license: Apache-2.0
metadata:
  author: CrestApps Team
  version: "1.0"
---

# Building on Follow-ups

Follow-ups owns "do something about this record again after some time". Never add a background task that looks for records to remind about, a "last reminded" column, or a cache of what was sent. Reference `CrestApps.OrchardCore.FollowUps.Abstractions` only (`.Core` when you test with the real queue), never the module.

The authoritative description is `src/CrestApps.Docs/docs/modules/follow-ups.md`. The engine is in `src/Core/CrestApps.OrchardCore.FollowUps.Core/Services/`: `DefaultFollowUpService` (people and modules change a follow-up), `FollowUpProcessor` (claims and settles), `FollowUpStepRunner` (sends one step and records it).

Not this block: reminders of a calendar event (`ICalendarReminderOffsetProvider`), re-engagement inside an automated conversation (an Omnichannel cadence), and bulk sends (Outreach).

## Add a kind

1. Write the handler, an `IFollowUpKindHandler` with one method, `SendAsync(FollowUpStepContext, CancellationToken)`. `context.FollowUp` has the `Subject` (a `RecordRef`), the `Recipient` (a `PartyRef`) and your `Data`; `context.Step.Number` and `context.IsLastStep` say which step it is.
2. Load the record first, and return `FollowUpStepResult.Stop(reason)` when it no longer needs following up. Do this even though you also cancel: the cancel and the step can cross.
3. Register it in a startup marked `[RequireFeatures(FollowUpsConstants.Features.FollowUps)]`, or depend on the feature:

   ```csharp
   services.AddFollowUpKind<ProposalFollowUpHandler>("ProposalFollowUp", kind =>
   {
       kind.DisplayName = LocalizationSource.Create<ProposalFollowUpHandler>("Proposal follow-up");
       kind.Description = LocalizationSource.Create<ProposalFollowUpHandler>("Asks the customer about a proposal they have not signed.");
       kind.DefaultOffsets = [TimeSpan.FromDays(2), TimeSpan.FromDays(5), TimeSpan.FromDays(10)];
   });
   ```

   A kind that warns before a date (a trial's end, an expiry) sets `kind.BeforeAnchor = true`: `AnchorUtc` is the date, and the positive offsets count back from it. Steps already due when it is scheduled are left out. Never use negative offsets.

   Always set `DisplayName` and `Description`: they title the settings card and name the notification type. The name is stored and never changes. Leave the handler type out for a kind whose steps are sent by a workflow; its steps wait while the Workflows feature is off.
4. Make sure your record has an `ITimelineAccessProvider` (`services.AddTimelineAccessProvider<T>()`, `CrestApps.OrchardCore.Timeline.Abstractions`). It says who may see the record, and so its follow-ups. Without one nobody sees them, not even an administrator.
5. Schedule it where the record starts to wait, and cancel it where it stops waiting, in the same unit of work as that change: `ScheduleAsync(new FollowUpRequest { Kind, Subject, AnchorUtc, Recipient, Data })` and `CancelAsync(kind, subject, reason)`. The caller's session saves both. `ScheduleAsync` returns `null` when the site turned the kind off; that is not an error. `CreatedBy` and `actor` take a user **id**, never a name. Always set `Recipient` when the follow-up is about writing to a person: personal data requests find it only by that.
6. Where your module deletes the record, call `CancelAllAsync(subject, reason)` in the same save. Content items do this by themselves. As a safety net the queue asks your record's `IRecordSource` before each step and cancels the follow-up when the id isn't found, so a source must return every record that exists, whoever asks and without an HTTP request; hide the title of one the reader may not see, don't leave it out.

Pausing, resuming and canceling are safe inside any save: they add a request to the caller's session, which is applied after the commit and before the next step is sent, so the queue can't fail the caller's save with a concurrency error. The follow-up you hold is not changed. Never load a `FollowUp` and save it yourself.

You get for free: the settings card (on or off, schedule, send window, business hours), the list, the timeline, pause and resume, the notification type, the workflow event, the recipe schema and the deployment step.

## What a handler returns

| Result | Use it when |
| --- | --- |
| `Sent(note)` | The message, notice or task is on its way. The note shows on the timeline |
| `Skipped(reason)` | There is nothing to say this time, but a later step may have something |
| `Stop(reason)` | The record no longer needs following up |
| `Retry(error)` or an exception | It could not be sent now. Tried 10 times while the send window is open, then the step is recorded as failed and the next one still comes |

Notes and reasons are shown to people who may view follow-ups: no secrets, no exception text.

Tell people with `IFollowUpNoticeSender` (a notification for a site user, an e-mail for anyone else), not with `IEmailService`. It returns `false` when the recipient can't be reached; decide between `Retry` and `Skipped`.

**Opt-outs are your handler's job.** Neither the queue nor `IFollowUpNoticeSender` knows who asked not to be contacted. A kind that contacts people who may opt out (leads, contacts) asks `IContactOptOutResolver` (`CrestApps.OrchardCore.Omnichannel.Core.Services`: `HasOptedOutAsync(contact, channel)`, `HasAddressOptedOutAsync(channel, address)`) before each step and returns `Stop`. A service message about an existing contract, such as a renewal notice, is the kind's own decision; write it down in your module's docs.

## Sent once, and the one limit

After the handler returns, its session is committed and the step is recorded on the follow-up as stored by then, even if a person paused or canceled it while the step went out. A recorded step is never sent again.

- Send last, after everything that can fail: a handler that throws after sending is asked again.
- A site that stops, or loses its database, between the send and the record sends the step again. So can a handler that runs over the five-minute lease. Where that would do harm, pass `{FollowUp.ItemId}:{Step.Number}` to the receiving system as an idempotency key. Never claim "exactly once" in docs or UI.
- Ended follow-ups are removed after the site's retention (365 days by default), so never use them as your own record of what was sent.
- Never change the `FollowUp` you are handed; use `IFollowUpService`, or return `Stop`.

- When several steps are overdue, only the latest is sent and the earlier ones are recorded as skipped. Don't write a handler that counts on seeing every step. One with failed tries is recorded as failed, with its error.

## Observers and workflows

`IFollowUpObserver` (`services.AddFollowUpObserver<T>()`) hears `Scheduled`, `StepDue`, `StepSkipped`, `StepFailed`, `Paused`, `Resumed`, `Canceled` and `Completed`. `Scheduled` is told in the caller's unit of work before it is saved; every other change is told after it is saved, each observer in a scope of its own, and a failing one is only logged. For a kind without a handler the observers send the step, so there a failure is retried. An observer that sends returns `true` from `SendsStepsOf(kind)`, as the Workflows one does; while none does, the steps wait. A step sent by workflows fails only when every workflow that took it up ended faulted; the retry starts them from the beginning. When one of them worked, the step counts as sent, since a retry would repeat its message, and the faulted ones stay among the workflow instances.

Workflow activities: **Follow-up Due Event** (filter `FollowUpKind`), **Schedule Follow-up Task** (Done, Skipped, Failed) and **Cancel Follow-up Task** (Done, NotFound).

## Show it on the record's page

From a shape your `[RequireFeatures(FollowUpsConstants.Features.FollowUps)]` startup registers:

```cshtml
@await Component.InvokeAsync("FollowUpTimeline", new { subject = "Proposal:" + Model.ItemId })
```

It checks the follow-ups permissions and the record's timeline access itself, and renders nothing without follow-ups. Its buttons are links, so it also works inside your page's form. Register an `IRecordSource` for your record (`AddRecordSource<T>()`), or lists show `Kind:Id` instead of a title.

## Tests to add

- A unit test of the handler: `Stop` when the record no longer waits, `Sent`, and what it does when the recipient can't be reached.
- A test that the record's own change schedules and cancels the follow-up, in one save.
- For a kind that writes to people who may opt out: `Stop`, and nothing sent, for one who did.
- A person who may not see the record doesn't see its follow-ups.
- Deleting the record cancels its follow-ups.
- To run the queue, model on `tests/CrestApps.OrchardCore.Tests/FollowUps/FollowUpProcessorTests.cs` (a SQLite store with a clock you move) or `tests/CrestApps.OrchardCore.FollowUps.IntegrationTests` (a real site; `FollowUpProcessor.RunDueAsync` in a tenant scope, background tasks off). Give a test kind an always-open window (`new FollowUpSendWindow()`), or the test depends on the time of day.

Update the docs page of your module, and `docs/engineering/building-blocks.md` when you extend this block.
