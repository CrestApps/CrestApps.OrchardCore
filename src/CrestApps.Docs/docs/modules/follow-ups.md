---
sidebar_label: Follow-ups
title: Follow-ups
description: "Follow up on any record on a schedule: register a kind, schedule, pause and cancel it, decide who sees it, and send each step inside a send window."
user_manual:
  - user-manual/administration/follow-ups
---

The **Follow-ups** module follows up on any record on a schedule: a proposal nobody signed after 2, 5 and 10 days, a payment setup that was never finished, a renewal that is coming up. A module registers a **kind** of follow-up with a default schedule and a handler that sends one step; the site changes the schedule, the send window and whether the kind is on. Steps run on the leased work queue, so a restart or a second node neither loses nor doubles one, and a step that was sent is recorded and never sent again.

| Feature ID | Name | Depends on |
| --- | --- | --- |
| `CrestApps.OrchardCore.FollowUps` | Follow-ups | [Timeline](timeline.md), which knows who may see a record (uses Business Hours, Notifications, Workflows, Deployment and CrestApps Recipes when they are on) |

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

The name is stored with every follow-up and never changes; it holds letters, digits, underscores and hyphens, 100 at most. `EnabledByDefault` is `true` and `DefaultSendWindow` is 9:00 to 17:00 in the site's time zone unless you set them. Business hours of a send window are read in the time zone of their own schedule, holidays included. Register the kind in a startup marked `[RequireFeatures("CrestApps.OrchardCore.FollowUps")]` when follow-ups are optional for your feature.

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
| `Retry(error)`, or an exception | The step is tried again after 5 minutes, then after twice as long each time, up to 6 hours, and only while the send window is open. After 10 failed tries it is recorded as failed and the follow-up goes on with its next step |

`AddFollowUpKind(name, configure)` without a handler registers a kind whose steps only start the **Follow-up Due Event** and the observers, so a workflow decides what each step sends. While the Workflows feature is off nothing would send them, so the steps wait without using up tries, as they do while the feature that registers their kind is off; the kind's card in the settings and the timeline say so. An observer of your own that sends such steps says so with `SendsStepsOf(kind)`. With Workflows on, a step still counts as sent when no workflow starts with the event. When a workflow fails:

- **Every workflow that took the step up failed**: the step was not sent, and it is tried again like any other. Each try starts those workflows over from the beginning, so put the sending last there too, or set the activity that can fail to retry itself; Follow-ups leaves such a workflow alone.
- **At least one of them worked**: the step counts as sent and none of them runs again, because a retry would repeat what the working one sent. The log names the ones that failed.

Either way the failed workflow is kept among the workflow's instances, for an administrator to look into.

### Notices

`IFollowUpNoticeSender` reaches the follow-up's `Recipient`: a site user (`PartyKinds.User`) through Orchard Core notifications, as the notification type `FollowUp.{kind}` that each person chooses delivery for, and any other party by e-mail to the address the party directory gives. It returns `false` when the recipient can't be reached. The e-mails carry the kind `follow-up-{kind}`; no settings page edits their templates yet.

:::warning[People who asked not to be contacted]
Follow-ups doesn't know who opted out, and `IFollowUpNoticeSender` doesn't check it. A kind that writes to people who may opt out, such as leads or contacts, asks `IContactOptOutResolver` (`CrestApps.OrchardCore.Omnichannel.Core.Services`) in its handler before each step and returns `Stop` when they did: `HasOptedOutAsync(contact, channel)` for a contact, `HasAddressOptedOutAsync(channel, address)` for an address. Whether a service message about an existing contract, such as a renewal notice, goes out all the same is the kind's own decision.
:::

## Schedule, pause, resume and cancel

`IFollowUpService` works in the caller's unit of work: the change is saved with the change it belongs to, by the caller's session, or dropped with it.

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

- `ScheduleAsync` returns `null` when the kind is off or has no steps, and throws `ArgumentException` for a kind nobody registers and for a record or recipient that is too long: `Kind:Id` holds 255 characters, for a record 100 of them for the kind. Scheduling the same kind about the same record again cancels the open follow-up and starts over. When two requests schedule it at the same moment, the newer follow-up stays and the other is canceled before it sends anything more, even when the newer one has ended by then. `Offsets` replaces the site's schedule for one follow-up.
- The kind of the `Recipient` is stored as its party source spells it, whatever case the caller used.
- `CancelAllAsync(subject, reason)` cancels every open follow-up of a record, whatever its kind. See [Deleted records](#deleted-records).
- `PauseAsync` holds the steps. `ResumeAsync` moves the steps still to come later by the time the follow-up was paused, so they keep their spacing.
- A pause, resume or cancellation is saved as a request next to your change and applied to the follow-up right after that save. The queue changes follow-ups at any moment, and this way it can never make your save fail. The request is applied before the next step is sent, even when the site stopped in between. Until your save, the follow-up reads as it was, so ask for one change of a follow-up in a unit of work.
- `CreatedBy` and the `actor` arguments are user **ids** (the `NameIdentifier` claim). The timeline shows the name the user has now.
- `ListBySubjectAsync` lists a record's follow-ups, newest first, with every step: when it was due, what became of it, when and why.
- A follow-up that has ended is kept as the record's history for a year, or as long as the site says. See [Ended follow-ups](#ended-follow-ups).

**Before a date.** Set `kind.BeforeAnchor = true` for a kind that warns about something to come, such as the end of a trial: `AnchorUtc` is then the date itself, and each offset says how long before it a step is sent. Offsets stay positive, in the code and on the settings page. A step whose time has already passed when the follow-up is scheduled is left out, so a trial of 3 days is not announced as ending in 7; when none is left `ScheduleAsync` returns `null`.

Whole days of an offset are counted on the calendar of the site's time zone, so a step keeps the anchor's time of day across a daylight saving change; hours and minutes are elapsed time. A step that comes due outside the send window waits for its next opening. A changed schedule applies to follow-ups scheduled after the change; the send window and whether the kind is on are read when a step is due, and a step that comes due while its kind is off is skipped.

**Overdue steps.** Two steps of a follow-up are never sent right after each other because both are overdue, such as after an outage, with an anchor in the past, or when a later step comes due while the send window is closed or a step is being tried again. Only the latest overdue step is sent; the ones before it are recorded as skipped, with a note on the timeline. One that was already tried and failed is recorded as failed instead, with its error, and `StepFailed` is told, so a broken handler stays visible.

**A window that never opens.** When the time of day and the business hours don't overlap in the next year, the steps wait and are looked at again once a day, so corrected settings or business hours take effect within a day. The kind's card in the settings warns about it, and so does the timeline of each follow-up that waits.

### Ended follow-ups

A follow-up is removed once it was completed or canceled longer ago than **Settings → Follow-ups → Ended follow-ups** says: 365 days by default, 3,650 at most, and 0 keeps them forever. The nightly retention task removes them in batches, and with them they leave the list and the record's timeline of follow-ups. Entries a module wrote on the record's own [timeline](timeline.md) stay.

One is kept longer: an ended follow-up that replaced one of the same kind and record that is still open stays until that one has ended too, because the open one would be sent without it.

### Deleted records

A follow-up ends with its record:

- **Content items**: removing one cancels its follow-ups, in the same save.
- **Records of a kind with an `IRecordSource`**: the source is asked before each step is sent, and a follow-up whose record it no longer finds is canceled. A source leaves out only the ids that don't exist, whoever asks, so a record somebody may not see is not mistaken for a deleted one.
- **Any other kind**: nothing tells that the record is gone, so the steps go on until your handler returns `Stop`.

Call `CancelAllAsync` where your module deletes a record, so its follow-ups end at once instead of at their next step.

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

`IFollowUpObserver`, registered with `services.AddFollowUpObserver<T>()`, hears `Scheduled`, `StepDue`, `StepSkipped`, `StepFailed`, `Paused`, `Resumed`, `Canceled` and `Completed`. `Scheduled` is told in the caller's unit of work, before it is saved. Every other change is told after it is saved, to each observer in a unit of work of its own; an observer that fails is logged and is not told again. The steps of a kind without a handler are the exception: the observers are what sends them, so `StepDue` runs before the step is recorded, and a failure is retried. The retry runs every observer again, so an observer that sends should be the only one that can fail. It returns `true` from `SendsStepsOf(kind)`; while no observer does, the steps of such a kind wait.

## Show a record's follow-ups

Any admin page shows the follow-ups of its record with the `FollowUpTimeline` view component, by name and without a reference to the module's assembly:

```cshtml
@await Component.InvokeAsync("FollowUpTimeline", new { subject = "Proposal:" + Model.ItemId })
```

It renders nothing for a reader without **View follow-ups** or who [may not see the record](#who-sees-which-follow-ups), and nothing for a record without follow-ups unless `showEmpty` is `true`. People with **Manage follow-ups** get **Pause**, **Resume** and **Cancel**, which come back to the page (or to `returnUrl`). Call it only while the Follow-ups feature is on: from a shape that a `[RequireFeatures("CrestApps.OrchardCore.FollowUps")]` startup registers, for example.

The list and the timeline show a record by the title and link the `IRecordSource` of its kind gives (`services.AddRecordSource<T>()`); without one they show `Kind:Id`. They name the recipient through the [`IPartySource`](parties.md) of its kind; without one, a user is shown by their name. A party that nothing names, such as a user who is gone, is shown as `Kind:Id`.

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

### Who sees which follow-ups

The first two permissions are not enough by themselves: the follow-ups of a record are part of its internal history, so a person also has to be allowed to see the record. The module that keeps the record answers that, with the same provider that opens its [timeline](timeline.md):

```csharp
services.AddTimelineAccessProvider<ProposalTimelineAccess>();
```

Follow-ups asks its `CanViewAsync` with `TimelineVisibility.Internal`. **Nobody sees the follow-ups of a kind of record without a provider**, not even an administrator, and they are still sent; so register one with your kind. Orders, tickets, work orders, mailing lists and content items have one.

A follow-up a person may not see is left out of the list, its pages and its count, and its page and actions answer 404.

Nobody can be allowed to see a record that is gone, so people with **Manage follow-ups** see and cancel the follow-ups of a [deleted record](#deleted-records) of any kind with an `IRecordSource`. They see its `Kind:Id`, the steps and their times, and not the recipient, the notes or the reasons. Pausing and resuming answer 404.

The list asks about every record its filters match, 500 follow-ups at a time, so on a site with a very long history **All states** without another filter takes longer than the open ones.

## Personal data

A [personal data request](personal-data.md) finds the follow-ups **for** a person by their recipient: their account, their customer or staff record, a customer or contact with one of their e-mail addresses, and the customer record a request starts from or a contact the CRM finds by phone. A phone number alone doesn't find a customer, so start the request from their record. It doesn't find a contact whose number other contacts share either. It doesn't find those for an account they belong to, or a follow-up without a recipient, so set `Recipient` when a follow-up is about writing to a person, even when your handler finds the address itself.

The export lists each follow-up with its values, reasons and step notes. An erasure cancels one that is still open, so nothing more is sent, and removes the recipient, the values (`Data`), the reasons, the last error and the step notes. The record, the steps and their times stay until the follow-up is removed. The erasure is applied right after the request is saved, like a cancellation. It doesn't reach what a step already handed on: a workflow instance that a step started keeps the input it was given, and your module erases what its handler stored.

## Recipes and deployment

The settings are site settings, imported with Orchard Core's `Settings` step. A kind that is left out keeps its defaults, and so does `RetentionDays`.

```json
{
  "steps": [
    {
      "name": "Settings",
      "FollowUpSettings": {
        "RetentionDays": 365,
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
