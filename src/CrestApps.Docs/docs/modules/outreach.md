---
sidebar_label: Outreach
title: Outreach
description: "The bulk-send engine behind broadcasts and campaigns: paged audiences, opt-outs, quiet hours, safe retries and progress."
---

| | |
| --- | --- |
| **Feature** | `CrestApps.OrchardCore.Outreach` (Outreach, enabled by the features that send through it) |
| **Core** | `CrestApps.OrchardCore.Outreach.Core` |
| **Abstractions** | `CrestApps.OrchardCore.Outreach.Abstractions` |
| **Category** | Communication |
| **Depends on** | Nothing. `OrchardCore.Email`, when enabled, adds the e-mail sender; Business Hours, when enabled, gives runs their sending hours |
| **Used by** | [Messaging broadcasts](../omnichannel/messaging-workspace.md#broadcasts-and-templates), [Marketing campaigns](marketing.md#campaigns), [invitations after a move from Moodle](learning-moodle.md#passwords-and-invitations) |

Every bulk send in the solution goes through one engine instead of each module looping over its own recipient list.
A module describes a send as an **outreach run** and plugs in what is specific to it; the engine pages the audience,
applies the policies, sends, retries and keeps count.

## A run

`OutreachRun` (collection `Outreach`, `OutreachRunIndex`) names:

| Part | Property | Who provides it |
| --- | --- | --- |
| Who it is for | `OwnerType`, `OwnerId` | The record the run sends for, such as a broadcast or a campaign |
| Who it goes to | `AudienceSource` | An `IOutreachAudienceSource`, which pages recipients with a cursor |
| How it is sent | `Sender`, `Channel`, `SenderAddress`, `ActorId` | An `IOutreachChannelSender` (`Email`, `Messaging`, …) |
| What is sent | `Template` (`Subject`, `Body`, `IsHtml`), `Renderer` | An `IOutreachTemplateRenderer`; without one the template is sent as it is (`Text`) |
| When it may send | `SendingHoursScheduleId` | A Business Hours schedule, for senders that observe quiet hours |
| When it starts, and how fast | `NotBeforeUtc`, `BatchInterval` | The module, for a planned send and for a sender without sending limits of its own: a batch of `PageSize` recipients each `BatchInterval` at most |
| Whose consent it needs | `ConsentChannel`, `ConsentContactKind`, `ConsentPurpose` | The consent channel (`Email`, `SMS`, …), the kind of person recipients are (`Customer`, `Contact`), and why the run contacts them (`Marketing`, or empty for every purpose) |
| How far it got | `Status`, `Cursor`, `BatchesCompleted`, `Sent`, `Queued`, `Skipped`, `Failed` | The engine |

`IOutreachEngine.StartAsync(run)` stores the run and queues its first batch in the caller's unit of work, so starting a
run is atomic with the change that asked for it. A run may start with counters and a cursor, which carries over
progress made before it existed. `CancelAsync(runId)` stops a run; batches still queued end without sending.
`GetRunsAsync(ownerType, ownerId, count)` lists the runs of a record, the newest first.

## How a run is sent

Each page of the audience is an `OutreachBatch` on the [leased work queue](commerce-extensions.md#the-rest-of-the-store)
(`ILeasedWorkQueue<T>`). The **Outreach** background task runs every minute and processes the due batches, each in its own
scope. A batch:

1. Is claimed for five minutes, so only one node sends it.
2. Waits without using an attempt when its run's sender, source or renderer is not enabled, or when the sender
   observes quiet hours (`IOutreachChannelSender.ObservesQuietHours`) and the run's sending hours are closed: the batch
   is due again when the schedule next opens.
3. Reads one page from the audience source at its cursor (`PageSize`, 50 by default).
4. For each recipient: skips it when the source marked it (`SkipReason`), it has no address, the consent service says
   it opted out of the run's `ConsentChannel`, or another `IOutreachRecipientPolicy` gives a reason; otherwise renders
   the template and sends. The
   batch saves the recipient's key after each one, together with what the sender stored, so a retried batch never
   sends twice to the same recipient.
5. When the page is done, adds its counts to the run, queues the next page and notifies the
   `IOutreachRunObserver`s, all in the transaction that completes the batch. The run completes after the last page.

A sender throws for a transient failure. The batch is then retried with an exponential back-off (1 minute, doubling, up
to 30 minutes), and after five failed attempts the run fails with the error. A send the sender refuses is counted as
failed and the run carries on. Completed batches are removed 30 days later by the `OutreachBatches` retention policy;
the run keeps the totals.

## Extending it

Register the pieces in your feature's startup with the helpers from `CrestApps.OrchardCore.Outreach.Core`, and depend on
the `OutreachConstants.Feature` feature:

```csharp
services
    .AddOutreachAudienceSource<MyAudienceSource>()
    .AddOutreachChannelSender<MyChannelSender>()
    .AddOutreachTemplateRenderer<MyTemplateRenderer>()
    .AddOutreachRecipientPolicy<MyOptOutPolicy>()
    .AddOutreachRunObserver<MyRecordObserver>();
```

- An **audience source** returns `OutreachAudiencePage` (`Recipients`, `NextCursor`, `null` on the last page). Give each
  recipient a stable `Key` within the run.
- A **channel sender** returns `OutreachSendResult.Success()`, `Queued()` (the channel accepted the message and sends
  it later itself, as an e-mail address at its sending limit does: the run counts it in `Sent` and in `Queued`, and the
  channel says what became of it; the Messaging channel asks the run's recipient policies again before it sends such a
  message, and drops it when the run was canceled) or `Failure(error)`, and throws when the failure is
  transient. The e-mail sender (`EmailOutreachChannelSender`, name `Email`) adds a plain-text part to HTML messages.
  Bulk e-mail goes through the `Messaging` sender on the Email Messaging Channel instead, so the sending address's
  limits, warm-up, suppression list and one-click unsubscribe apply.
- A **template renderer** returns `OutreachContent`. An HTML message sets `IsHtml`, its `TextBody` (the text a sender
  sends with it, and the messaging workspace keeps) and, when it carries its own unsubscribe link, `UnsubscribeUrl`,
  which the `Messaging` sender puts in the one-click unsubscribe headers instead of the channel's own link.
- A **recipient policy** returns a skip reason (`OutreachConstants.SkipReasons`) or `null`. Consent is already
  covered (see below); add a policy only for a rule the consent service does not know.
- A **run observer** copies the run's counters and status onto your record. It runs in the batch's transaction and
  must not commit.
- An **audience provider** (`IOutreachAudienceProvider`, `services.AddOutreachAudienceProvider<T>()`) offers named
  audiences that other features let people pick, such as a mailing list for a Marketing campaign or a messaging
  broadcast: `Name`, `DisplayName`, `Supports(channel)`, `ListAsync()` and `FindAsync(id)` (each an
  `OutreachAudienceOption` with an id, a name and whether it can be sent to now), and `ConfigureAsync(run, id)`, which
  points a run at the audience (its audience source, consent purpose and unsubscribe scope, in the run's
  `OutreachConstants.UnsubscribeScopeKindProperty` and `UnsubscribeScopeIdProperty`).

## Consent and opt-outs

The engine asks [`IConsentService`](../omnichannel/management.md#consent-may-we-reach-them) about every recipient of a
run that names a `ConsentChannel`, just before it is sent, with the run's `ConsentContactKind`, the run's
`ConsentPurpose` and the recipient's `ContactId`. With a purpose, such as `Marketing`, a recipient who opted out of that
purpose is skipped too (a "stop all marketing" from the [e-mail preferences page](consent.md)); without one, only a
recipient who opted out of every purpose is (see [purposes](consent.md#purposes)). A recipient any consent source reports as opted out (a STOP keyword, a do-not-text flag on any record that
holds the number, an unsubscribe link, a customer who doesn't accept marketing) is counted as skipped. Because the
question is asked at send time, an opt-out recorded after the run started still stops the message. A source that
can't tell right now (`ConsentStatus.IsUnknown`, such as the survey invitations source while its key can't be read) has
no say: the other sources still decide, so one module's unreadable store neither fails the run nor skips every
recipient. A run without a `ConsentChannel` leaves consent to its sender, and no check is made while no feature
registers the consent service.

## The two built-in senders of runs

| Record | Source | Sender | Renderer | Policies |
| --- | --- | --- | --- | --- |
| Messaging broadcast | `MessagingBroadcastRecipients`: the broadcast's recipient list, by position | `Messaging`: each recipient on their own, as bulk mail that opens no conversation until the recipient replies; quiet hours where the channel observes them; a message the channel holds back counts on the broadcast as queued until it is sent | `Text` | Consent on the broadcast's channel, as a CRM contact |
| Marketing campaign | `MarketingSegment`: the segment's customers, by document id; customers who don't accept marketing are skipped. A campaign to a mailing list reads `MailingList`: the list's subscribed members | `Messaging`, on the `Email` channel from the campaign's e-mail address, as a broadcast is sent: the HTML as written, its text, and the campaign's own unsubscribe link in the one-click headers | `MarketingCampaign`: the campaign's Liquid and the address's unsubscribe link to the e-mail preferences page (`IsHtml`, `TextBody`, `UnsubscribeUrl`) | Consent on `Email`, as a commerce customer (a list's member by address), for the `Marketing` purpose |

[Mailing Lists](mailing-lists.md#sending-to-a-list) adds the `MailingList` audience source (the subscribed members of one list) for runs a module starts.
