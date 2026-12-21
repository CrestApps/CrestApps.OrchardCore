---
sidebar_label: Follow-ups
title: Follow-ups
description: "Follow-ups is a building block any module extends: register a kind of follow-up with its default schedule and the handler that sends a step, schedule it about any record, and pause, resume or cancel it from code, a workflow or the admin."
user_manual:
  - user-manual/administration/follow-ups
---

The **Follow-ups** module follows up on any record on a schedule: a proposal nobody signed after 2, 5 and 10 days, a payment setup that was never finished, a renewal that is coming up. A module registers a **kind** of follow-up with a default schedule and a handler that sends one step; the site changes the schedule, the send window and whether the kind is on. Steps run on the leased work queue, so a restart or a second node neither loses nor doubles one, and a step that was sent is recorded and never sent again.

| Feature ID | Name | Depends on |
| --- | --- | --- |
| `CrestApps.OrchardCore.FollowUps` | Follow-ups | none (uses Business Hours, Notifications, Workflows, Deployment and CrestApps Recipes when they are on) |

Projects: `CrestApps.OrchardCore.FollowUps.Abstractions` (models and contracts: reference it from your module's `.Core` or from the module), `CrestApps.OrchardCore.FollowUps.Core` (the service, the queue and its step runner) and `CrestApps.OrchardCore.FollowUps` (the module). The module registers no kind of its own.

Follow-ups are for a sequence of steps about a record, counted from a moment in the past or future. Reminders of calendar events ("starts in 15 minutes") belong to [Calendars](calendars.md).

## Register a kind

```csharp
services.AddFollowUpKind<ProposalFollowUpHandler>("ProposalFollowUp", kind =>
{
    kind.DisplayName = LocalizationSource.Create<ProposalFollowUpHandler>("Proposal follow-up");
    kind.Description = LocalizationSource.Create<ProposalFollowUpHandler>("Asks the customer about a proposal they have not signed.");
    kind.DefaultOffsets = [TimeSpan.FromDays(2), TimeSpan.FromDays(5), TimeSpan.FromDays(10)];
});
```

The name is stored with every follow-up and never changes; it holds letters, digits, underscores and hyphens, 100 at most. `EnabledByDefault` is `true` and `DefaultSendWindow` is 9:00 to 17:00 in the site's time zone unless you set them. Register the kind in a startup marked `[RequireFeatures("CrestApps.OrchardCore.FollowUps")]` when follow-ups are optional for your feature.

The handler sends one step:

```csharp
public sealed class ProposalFollowUpHandler : IFollowUpKindHandler
{
    private readonly IProposalStore _proposals;
    private readonly IFollowUpNoticeSender _notices;

    public ProposalFollowUpHandler(IProposalStore proposals, IFollowUpNoticeSender notices)
    {
        _proposals = proposals;
        _notices = notices;
    }

    public async Task<FollowUpStepResult> SendAsync(FollowUpStepContext context, CancellationToken cancellationToken = default)
    {
        var proposal = await _proposals.FindByIdAsync(context.FollowUp.Subject.Id, cancellationToken);

        if (proposal is null || proposal.IsSigned)
        {
            return FollowUpStepResult.Stop("The proposal no longer waits for a signature.");
        }

        var sent = await _notices.SendAsync(new FollowUpNotice
        {
            FollowUp = context.FollowUp,
            Subject = $"Your proposal {proposal.Number}",
            Text = "Do you have any questions about it?",
        }, cancellationToken);

        return sent ? FollowUpStepResult.Sent() : FollowUpStepResult.Retry("The customer could not be reached.");
    }
}
```

| Result | What happens |
| --- | --- |
| `Sent(note)` | The step is recorded as sent. A `null` result counts as sent |
| `Skipped(reason)` | Nothing was sent this time; the next step still comes |
| `Stop(reason)` | The follow-up is no longer needed: this step and the ones after it are canceled |
| `Retry(error)`, or an exception | The step is tried again after 5 minutes, then after twice as long each time, up to 6 hours. After 10 failed tries it is recorded as failed and the follow-up goes on with its next step |

`AddFollowUpKind(name, configure)` without a handler registers a kind whose steps only start the **Follow-up Due Event** and the observers, so a workflow decides what each step sends.

### Notices

`IFollowUpNoticeSender` reaches the follow-up's `Recipient`: a site user (`PartyKinds.User`) through Orchard Core notifications, as the notification type `FollowUp.{kind}` that each person chooses delivery for, and any other party by e-mail to the address the party directory gives. It returns `false` when the recipient can't be reached. The e-mails carry the kind `follow-up-{kind}`; no settings page edits their templates yet.

## Schedule, pause, resume and cancel

`IFollowUpService` works in the caller's unit of work: the change is saved with the change it belongs to, by the caller's session.

```csharp
var subject = new RecordRef("Proposal", proposal.ItemId);

await _followUps.ScheduleAsync(new FollowUpRequest
{
    Kind = "ProposalFollowUp",
    Subject = subject,
    AnchorUtc = proposal.SentUtc,
    Recipient = proposal.Customer,
    Data = new Dictionary<string, string> { ["Number"] = proposal.Number },
}, cancellationToken);

// Signed:
await _followUps.CancelAsync("ProposalFollowUp", subject, "Signed.", cancellationToken);
```

- `ScheduleAsync` returns `null` when the kind is off or has no steps, and throws `ArgumentException` for a kind nobody registers. Scheduling the same kind about the same record again cancels the open follow-up and starts over. `Offsets` replaces the site's schedule for one follow-up.
- `PauseAsync` holds the steps. `ResumeAsync` moves the steps still to come later by the time the follow-up was paused, so they keep their spacing.
- `ListBySubjectAsync` lists a record's follow-ups, newest first, with every step: when it was due, what became of it, when and why.
- A follow-up that has ended is kept as the record's history. Nothing removes it.

Whole days of an offset are counted on the calendar of the site's time zone, so a step keeps the anchor's time of day across a daylight saving change; hours and minutes are elapsed time. A step that comes due outside the send window waits for its next opening. A changed schedule applies to follow-ups scheduled after the change; the send window and whether the kind is on are read when a step is due, and a step that comes due while its kind is off is skipped.

## When a step is sent

The **Follow-ups** background task runs every minute. Each due follow-up is claimed for five minutes and its step is handled in a unit of work of its own:

1. The handler sends the step.
2. What the handler saved through the tenant's session is committed.
3. The step is recorded on the follow-up as it is stored by then. When someone paused or canceled the follow-up while its step went out, it stays paused or canceled and the step still counts as sent, so resuming it does not send the step again.
4. The observers and workflows are told.

:::warning[A step can be sent twice after a crash]
Sending a message and recording it can't be one transaction. When the site stops, or loses its database, after the handler sent and before step 3, the step is still scheduled, and it is sent again once its claim ends. The same can happen when a handler takes longer than five minutes, because another node may then take the step over. Where a second message would do harm, give the receiving system an idempotency key made of the follow-up's id and the step's number (`{context.FollowUp.ItemId}:{context.Step.Number}`).
:::

A handler that fails after it sent, or leaves something in the session that can't be saved, is asked again too, so send last, after everything that can fail.

## Follow what happens

`IFollowUpObserver`, registered with `services.AddFollowUpObserver<T>()`, hears `Scheduled`, `StepDue`, `StepSkipped`, `StepFailed`, `Paused`, `Resumed`, `Canceled` and `Completed`. A change made through `IFollowUpService` is told in the caller's unit of work, before it is saved. A change the queue makes is told after it is saved, to each observer in a unit of work of its own; an observer that fails is logged and is not told again. The steps of a kind without a handler are the exception: the observers are what sends them, so `StepDue` runs before the step is recorded, and a failure is retried.

## Show a record's follow-ups

Any admin page shows the follow-ups of its record with the `FollowUpTimeline` view component, by name and without a reference to the module's assembly:

```cshtml
@await Component.InvokeAsync("FollowUpTimeline", new { subject = "Proposal:" + Model.ItemId })
```

It renders nothing for a reader without **View follow-ups**, and nothing for a record without follow-ups unless `showEmpty` is `true`. People with **Manage follow-ups** get **Pause**, **Resume** and **Cancel**, which come back to the page (or to `returnUrl`). Call it only while the Follow-ups feature is on: from a shape that a `[RequireFeatures("CrestApps.OrchardCore.FollowUps")]` startup registers, for example.

The list and the timeline show a record by the title and link the `IRecordSource` of its kind gives (`services.AddRecordSource<T>()`); without one they show `Kind:Id`.

## Workflows

| Activity | What it does |
| --- | --- |
| **Follow-up Due Event** | Starts once per step that is sent, for one kind or for every kind. Input: `FollowUpId`, `Kind`, `Subject`, `SubjectKind`, `SubjectId`, `RecipientKind`, `RecipientId`, `Step`, `StepCount`, `IsLastStep`, `DueUtc`, `AnchorUtc` and the follow-up's `Data` |
| **Schedule Follow-up Task** | Starts a follow-up about a record, on the kind's schedule or one given here. Outcomes **Done** (with the output `FollowUpId`), **Skipped** (the kind is off or has no steps) and **Failed** |
| **Cancel Follow-up Task** | Cancels the open follow-ups of a kind about a record. Outcomes **Done** and **NotFound**, with the output `CanceledFollowUps` |

## Permissions

| Permission | Key |
| --- | --- |
| View follow-ups | `ViewFollowUps` |
| Manage follow-ups | `ManageFollowUps` (also grants View follow-ups) |
| Manage follow-up settings | `ManageFollowUpSettings` |

The Administrator role gets all three.

## Recipes and deployment

The settings are site settings, imported with Orchard Core's `Settings` step. A kind that is left out keeps its defaults.

```json
{
  "steps": [
    {
      "name": "Settings",
      "FollowUpSettings": {
        "Kinds": {
          "ProposalFollowUp": {
            "Enabled": true,
            "Offsets": [ "2.00:00:00", "5.00:00:00", "10.00:00:00" ],
            "SendWindow": {
              "From": "09:00:00",
              "To": "17:00:00",
              "HoursScheduleId": null
            }
          }
        }
      }
    }
  ]
}
```

The **Follow-up settings** deployment step exports them. The follow-ups themselves are the state of a queue and are not exported.
