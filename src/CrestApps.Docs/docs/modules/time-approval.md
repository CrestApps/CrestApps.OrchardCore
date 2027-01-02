---
sidebar_label: Time Approval
title: Time Approval
description: "Approval of people's time per period through Approvals, locked and reversed time, rate snapshots and billable items for the minutes no agreement covers, the Workforce timesheet link and pay inputs."
user_manual:
  - user-manual/workforce/time-approval
---

The **Time Tracker Approvals** module (`CrestApps.OrchardCore.TimeTracker.Approvals`) approves people's [Time Tracker](./time-tracker.md) time per period before it is billed or paid, and posts approved billable time: a rate snapshot per entry and a billable item for the minutes an agreement doesn't cover. It adds no second timesheet record and no billable flag on entries: billable is the stage's **Billable** category.

| Feature | Feature ID | What it adds |
| --- | --- | --- |
| **Time approval** | `CrestApps.OrchardCore.TimeTracker.Approvals` | Time approvals per person and period, the `TimeApproval` approval type and its seeded policy, the lock on submitted and approved time, reversals, posting, My Week, Time Approvals, recipe and deployment steps, workflow events and tasks, and the Time Approval report data source. Needs Time Tracker, Approvals, Staff and Rates. |

The screens are described in the User Manual: [Time Approval](../user-manual/workforce/time-approval.md).

## Work roles on entries

`TimeEntry.WorkRoleId` is the [Rates](./rates.md) work role the time is done as; it prices the entry. Time Tracker fills it, and the stage, from `ITimeEntryDefaultsProvider`s when an entry is created, lowest `Order` first, each value from the first provider that has one: the record the time is logged on (`TimeEntryDefaultsOrder.Subject`; Tickets gives the desk's ticket stage), then the person (`TimeEntryDefaultsOrder.Person`; Rates gives the default work role of the staff record). Register one with `services.AddTimeEntryDefaultsProvider<T>()`. The role is changed on the Time Entries page (`ITimeTrackerService.SetWorkRoleAsync`, kept with a reason). `TimeEntryIndex` has `WorkRoleId` and `ApprovalState` columns; an entry with no role is rated as the person's default.

## Periods

A period is the person's pay period when they have a Payroll pay profile with a pay schedule (`PaySchedule.PeriodOn`); otherwise the default of **Settings > Professional services** when the Professional Services feature is on (weekly, every two weeks, twice a month or monthly, worked out by the same `PaySchedule.PeriodOn`); otherwise the week from Monday to Sunday. Days are counted in the person's time zone (the staff record's, else the site's). Other modules add `ITimeApprovalPeriodProvider`s, asked lowest `Order` first.

## Approval

`ITimeApprovalService`:

| Command | What it does |
| --- | --- |
| `SubmitAsync(userId, date, actor)` | Refuses time still running (`open-entries`) and a day over 24 hours or an entry longer than 24 hours (`over-24h`); asks Approvals for a request of type `TimeApproval`, then stamps the period's entries `Submitted` with the approval's id. |
| `ApproveAsync` / `RejectAsync` | Approve a submitted period or send it back directly, without deciding its request; nothing in the product calls them. People decide in Approvals: when the request closes, the approval type's handler makes the period follow it, inside the decision's own save, and an approved period is posted after that save. |
| `RecallAsync(approvalId, actor, reason)` | A submitted period: its pending request is withdrawn, which opens the period in the same save. Refused with `busy` while someone is deciding the request, and with `already-approved` when the caller saw a submitted period that was approved since: its person may recall a submitted period, but only an approver takes approved time back. An approved or posted period: its billable items are withdrawn and its rate snapshots kept; refused with `already-invoiced` once an item is on an invoice. Refused with `covered-by-later-period` when a period submitted later also covers this time: recall that one first. Until then, approved time of this period is corrected by a reversal. Refused with `not-approved` for an open period. |
| `ApprovePeriodAsync` | Approves a period approved elsewhere in one step, such as the Workforce timesheet (one approval per person and period, D-12). While any submitted period of the person that overlaps it waits for its approval request, whatever its first day, it is refused with `request-pending` and left to the request's approvers, so no stage of its policy is skipped. A request that is closed holds nothing. |
| `ReverseAsync(reversal, actor)` | Changes an entry of an approved period under a lock bypass; the change is kept on the entry with the reason prefixed "Reversal:", and a posted period is posted again. Nobody reverses their own entry: a second person corrects approved time. |

Each command takes a distributed lock per person (`TIMETRACKER_APPROVAL_{userId}`) and reads the approval as it is stored inside it, not the copy the page read before. Approve, reject, recall and `ApprovePeriodAsync` run through `LockedChanges.ChangeLockedAsync`, so they commit before the lock is released; observers and posting follow. A recall also takes the period's posting lock. A decision in Approvals saves the request and the period together under the request's lock, and a recall withdraws the request first, so an approval and a recall made at once leave one result.

Periods may overlap, since a timesheet follows the pay-period calendar of its time clock policy and a submitted period the person's pay schedule. An entry belongs to one approval at a time: a second approval takes only the entries that no approved or posted approval holds, and submitting, posting, recalling or sending back a period leaves the entries of the other approval alone. A submitted period is approved without the time another approval held when it was submitted, also when that approval is sent back meanwhile; that time is submitted again in its own period. So the same time is never approved, posted or billed twice. When another approval holds all the time, a timesheet approves nothing more, and submitting is refused with `already-approved`. With the Workforce Time Clock on, whoever approves a timesheet gets a warning when its time wasn't approved.

The `TimeApproval` policy (technical name `TimeApproval`) is seeded with one stage whose approvers are the person's **Manager** and anyone with **Approve the time of the people one manages** (`ApproveTime`). The type handler limits the permission approvers to the people they manage through the reporting line, or anyone with **View anyone's time and the time report**. `ITimeApprovalApproverSource` adds approvers per request (Projects adds project managers); the people it names decide the request without either permission, and so does the delegate of a named approver or of the person's manager.

`ITimeEntryLock` (Time Tracker) is asked before time is added, inserted, changed or removed; Time Approval's lock refuses any change inside a submitted, approved or posted period. Time another clock keeps (`ManagedBy`) is synced by that clock and isn't locked here.

## Posting

`ITimeEntryPostingService.PostAsync(approvalId)` runs under a lock per approval:

1. Every entry of the period whose stage is billed (the **Billable** category, or every stage when there is none), that the record it is logged on bills (`ITimeEntryBillingRule`, added with `AddTimeEntryBillingRule<T>()`; Tickets bills nothing for a ticket marked **No charge** or **Not billable**, and Projects nothing for a **Fixed price** or non-billable project or a project of no account) and that isn't work order labor (`Source` `WorkOrder` or `SourceRef` `WorkOrder:{id}`) gets a `RateSnapshot` from `IRateResolver`, kept on the entry and never changed. The rate request carries the work's scopes: its agreement, its customer, and, for project task time, its project, so project rate cards price it. An entry under a minute (it rounds to none) and time an invoice already bills by hand are posted with nothing billed; they never stop the period.
2. Entries charged to a record ask the `ITimeChargeCoverageProvider` of its kind for the cover. Agreements answers from the agreement's kind and its entitlement balances: a **Fixed price** agreement covers all its time (its milestones bill it), a **Per incident** agreement (an Incidents entitlement) covers all, an Unlimited entitlement covers all, an Hours entitlement covers every entry that counts in its hours, the overage included (Agreement Billing bills that once a period closed, at the agreement's own rate; turn it on, or nothing bills it), and time that waits for a renewal, and a Money entitlement (a retainer) covers what its remaining amount buys at each entry's rate. Time and materials covers none. The balances count the usage the modules report: Tickets counts ticket time, Time Approval counts project task time against hours (with Projects on) and draws a retainer with the time posted under it, as money at its snapshot rate; time no module counts against an Hours entitlement is not covered, so it is billed. Time charged to nothing is billed in full to the customer an `ITimeEntryPartyResolver` names (Tickets: the ticket's account).
3. `TimeEntryPostingCalculator` turns that into billed minutes per entry; the amount is minutes / 60 × rate, rounded half away from zero to cents.
4. With Invoicing Billing on, each entry with billed minutes gets one billable item (`SourceType` `TimeEntry`, `SourceId` the entry id, an id made from the entry), so posting again changes nothing. An item not yet invoiced follows the entry; an invoiced item stays, more minutes become a second item, and fewer minutes are recorded on the entry as a credit to issue on the invoice.

A failed posting leaves the period approved with the reason; the **Time approval posting** background task posts approved periods again every ten minutes. Time Tracker's billable source of Invoicing offers only time whose period is still open, and time submitted for approval can't be billed by hand (`SetBilledAsync` refuses it), so the same minutes are never billed twice.

With Payroll on, a pay code chosen under **Settings > Time approval** makes approved Payable time of people with a pay profile into pay inputs (source kind `TimeApproval`), except for people whose time a time clock keeps. Approved time off in the period is left to its own pay inputs; the rest of the period is still paid.

## Recipes, deployment and workflows

The `TimeApprovals` recipe step creates or updates approvals by `ItemId`, else by person and period; the **Time approvals** deployment step exports them. Workflow events: **Time Approval Changed**, **Submitted**, **Approved**, **Rejected**, **Recalled**, **Posted** and **Time Entry Posted**; tasks: **Submit Time Approval**, **Recall Time Approval** and **Post Time Approval**.

## Reports

With Data Pipelines on, the **Time approval** data source has the **Time approval compliance** data set: one row per person and period with its status, when it was submitted and decided, whether it was submitted after its last day, and its hours. It also has the **Time entries** data set: one row per closed time entry with its person, stage, minutes, what it is charged to, its work role, where it is in its approval and the billable item and invoice it was posted to. Both data sets show a reader the approvals and entries their scope allows (`ITimeApprovalAccessService`): their own, the people they manage, or everyone's with *View time entries*. Professional Services Analytics joins the time entries with the other blocks' data sets for utilization and realization.
