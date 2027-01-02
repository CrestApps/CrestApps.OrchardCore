---
sidebar_label: Follow-ups
title: Follow-ups
description: See which follow-ups about your records are on their way, pause, resume or cancel one, and set when each kind is sent.
technical_manual:
  - modules/follow-ups
---

A follow-up reminds someone about a record on a schedule, such as a customer who has not signed a proposal after 2, 5 and 10 days. Each reminder is a **step**. Features start follow-ups for you and stop them when they are no longer needed; here you see what was sent and what is still to come, hold one back, and choose the schedule.

| | |
| --- | --- |
| **Menu** | **Content** → **Follow-ups**, **Settings** → **Follow-ups** |
| **Permission** | View follow-ups to see them; Manage follow-ups to pause, resume and cancel; Manage follow-up settings for the settings |
| **Feature** | Follow-ups |

<AskYourAdmin />

## See the follow-ups

1. Open **Content** → **Follow-ups**. The list opens on the open follow-ups, the one whose next step is due first on top.
2. Narrow it with **Kind**, **State** (**Open**, **Active**, **Paused**, **Completed**, **Canceled** or **All states**) and **Next step due** (**Due now**, **Due today** or **Due this week**), which leaves out paused follow-ups.
3. Choose **View** to see every follow-up about that record, step by step. Some records also show this card on their own page.

You see only the follow-ups of records you may see yourself. Is one missing? Ask your administrator for access to the record.

When a record is deleted, its follow-ups are canceled, at once or when their next step is due. If you have the Manage follow-ups permission, you still find them in the list, marked **the record was deleted**, and can cancel one that is still open. Only its steps are shown, not who it was for.

Each step shows what became of it, in your time zone:

| Step | What it means |
| --- | --- |
| **Next** | The step that is sent next, with when it is due |
| **Scheduled** | A later step |
| **On hold** | The next step of a paused follow-up |
| **Sent** | It was sent, with when |
| **Skipped** | Nothing was sent this time, with why. When several steps are overdue at once, only the latest is sent and the ones before it are skipped |
| **Not sent** | It could not be sent: every try failed, or a try failed and a later step came due before the next one. The steps after it still come |
| **Canceled** | The follow-up ended before it was sent |

When a try to send a step fails, the step says when it is tried next. The card also names who scheduled, paused or canceled the follow-up.

## Pause, resume or cancel a follow-up

- Choose **Pause** to hold the steps still to come, for example while you talk to the customer.
- Choose **Resume** to go on. The steps still to come move later by the time the follow-up was paused, so they keep their spacing.
- Choose **Cancel**, then **Cancel follow-up**, to stop it for good. A canceled follow-up can't be resumed.

A step that was already on its way when you paused or canceled still goes out, once, and shows as **Sent**.

## Set when follow-ups are sent

1. Open **Settings** → **Follow-ups**. There is a card for each kind of follow-up your features offer. When the page says that no feature sends follow-ups, there is nothing to set yet.
2. Change the fields below and choose **Save**.

| Field | What it does |
| --- | --- |
| **Send these follow-ups** | Turns the kind on. When it is off, no new follow-up starts and the steps of open ones are skipped |
| **Schedule** | When each step is sent, as days after the start separated by commas, such as `2, 5, 10`. Add **h** for hours, such as `4h`. At most 20 steps, each up to a year. Open follow-ups keep the schedule they started with. Some kinds count back from a date instead, such as the end of a free trial: their card says **days before the date**, and `1, 7` sends one step 7 days before it and one the day before |
| **Send from** and **Send until** | The time of day steps may be sent, in the site's time zone. A step that comes due outside it waits for the next time it opens |
| **Business hours** | Only sends while a business hours schedule is open, so weekends and holidays are left out. They are read in the schedule's own time zone. Shown when the Business Hours feature is on. See [Business hours schedules](./business-hours-schedules.md) |

The last card, **Ended follow-ups**, says how many days a follow-up is kept after it was completed or canceled: 365 unless you change it, and 0 keeps it forever. Older ones are removed for good every night.

:::warning[Nothing sends these follow-ups]
The steps of this kind are sent by workflows, and the Workflows feature is off. They wait, and are sent after your administrator turns it on. A follow-up shows a similar message when the feature its kind belongs to is off.
:::

:::warning[The saved business hours don't apply]
The kind has business hours, and the Business Hours feature is off. Steps are still sent between the times you set, on weekends and holidays too. The business hours apply again when the feature is turned on.
:::

:::warning[The send window is never open]
You see this on the kind's card, and on the follow-ups that wait, when the times and the business hours of a kind don't overlap, such as sending from 18:00 with business hours that end at 17:00. Nothing is sent until you correct one of them; the steps then go out within a day.
:::

## Choose how follow-ups reach you

A follow-up for someone with an account on the site comes as a notification. Each kind has its own type in your notification settings, so you choose how it reaches you. Anyone else gets an e-mail.
