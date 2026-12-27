---
sidebar_label: Time Tracker
title: Time Tracker
description: "Track time by stages you set up: clock in, switch stages, keep manager edits with a reason, and report time by category."
user_manual:
  - user-manual/workforce/time-tracker
---

The **Time tracker** module (`CrestApps.OrchardCore.TimeTracker`, with `TimeTracker.Abstractions` and `TimeTracker.Core`) records how people spend their working time. A person is always in at most one **stage**, such as Work, Break or Lunch; each stage counts toward any number of **categories**, such as Payable, Billable, Break or Vacation, and the report totals each category. It needs only Users, so it works on sites without workforce planning.

The admin screens are described in the User Manual: [Time Tracker](../user-manual/workforce/time-tracker.md). With Orchard Core AI Agent on, six AI tools read and change time: see [Time Tracker tools](../ai/tools.md#time-tracker-tools).

<YouTube video="time-tracker" title="Video overview of Time Tracker" />

## Features

| Feature | Id | Depends on |
| --- | --- | --- |
| Time Tracker | `CrestApps.OrchardCore.TimeTracker` | Users, CrestApps Users |

It works with other features when they are on:

| Feature on | What it adds |
| --- | --- |
| Audit Trail | Every recorded, ended, changed and removed entry, with who and why. |
| Recipes, Deployment | The `TimeTracker` recipe step and deployment step. |
| CrestApps Recipes | The steps' schemas (`IRecipeStep`, deployment step schema). |
| Tickets | A desk names the stage its ticket work is recorded in; agents start and stop working on a ticket from its page (`Source` `Ticket`), and each ticket shows its time by person. See [Tickets](tickets/integrations.md#time-on-tickets). |

## Records

All live in the `TimeTracker` YesSql collection, each with its own index table.

- **`TimeCategory`**: `Name` (unique), `Code`, `Color`, `Position` (the report column order), `Factor` (how a minute counts: 1 as it is, 1.5 half again, such as an overtime premium) and `Enabled`.
- **`TimeStage`**: `Name` (unique), `Code` (for exports and mapping Contact Center states), `Color`, `Position`, `CategoryIds`, `SelfService` (people pick it on their clock; off for stages that come only from integrations or managers) and `Enabled`.
- **`TimeEntry`**: `UserId` and `UserName`, `StageId`, `StartUtc`, `EndUtc` (none while the person is in it), `Source` (`Self`, `Manager`, `Kiosk`, `Mobile`, `ContactCenter`, `TimeOff`, `Api`, `Import`, `Ticket`) with `SourceRef` (what in the source the entry stands for, such as `Ticket:{id}`), `ChargedTo` (the record the time counts against, such as `Agreement:{id}`, a `RecordRef`), `Note`, `ManagedBy` (the clock that keeps it, if another one does), `CreatedBy` and `Changes` (each with when, who, why and what it was before).

`TimeEntryIndex` keeps the person, stage, start, end (the far future while open), whether it is open, and the source.

## Behavior

`ITimeTrackerService` does every change, under a distributed lock per person (`TIMETRACKER_USER_{id}`), saving before the lock is let go.

- **`SwitchAsync`** puts a person in a stage from now: it clocks them in, or ends the stage they are in at this second and starts the new one, so the day has no gaps or overlaps. Switching to the stage they are in, for the same source ref, changes nothing; the same stage for another source ref (another ticket, say) ends one entry and starts the next.
- **`ClockOutAsync`** ends the stage they are in.
- **`AddAsync`** records an entry that has ended (a manager's, an import's, approved time off). **`UpdateAsync`** changes a stage, times or note and needs a reason, kept in `Changes`. **`DeleteAsync`** needs a reason too. None of them lets a person's entries overlap or time be recorded in the future.
- **`InsertAsync`** records an ended entry over the person's other time kept here, such as work logged on a record after the fact (Tickets' **Log time**): the time it covers is cut around it (an entry it falls inside becomes two, one it covers whole is removed), so the person keeps one entry at a time and their total doesn't change. It never cuts time from the entry's own `Source` or time another clock keeps (`ManagedBy`); an entry overlapping them is refused. When an entry becomes two, the second one keeps the id of the entry it was cut from in `OriginId`, through later splits too, so what counts time by entry still knows it as the same work. A synchronized clock (`ManagedBy`) that splits an entry does the same. Each cut entry keeps what it was and the reason in `Changes`, and observers hear `Edited`, `Created` and `Deleted` as usual.
- **`ListAsync`** lists entries by people, stage, range, source (`TimeEntryQuery.Source`), source ref (`TimeEntryQuery.SourceRef`, or several with `SourceRefs`) and what they are charged to (`TimeEntryQuery.ChargedTo`), so another module finds the time recorded for one of its records, or all of its records.
- **What time counts against** (`TimeEntry.ChargedTo`, in the index) is set once, when an entry with a source ref is created (by `SwitchAsync`, `AddAsync`, `InsertAsync` or a sync), inside the same lock and save: each `ITimeEntryChargeResolver` is asked in turn and the first that answers wins. It is never asked again, so a later change to the source record (a ticket moved to another agreement) leaves the time already logged where it was. The pieces of an entry that `InsertAsync` or a sync cuts around other time keep it. When the index gained the column, the **TimeTracker.ChargeEntries** resumable step asked the resolvers about the entries logged before, a page at a time.
- **`GetTotalsAsync`** totals a range for each person, or each person and day in a time zone (an entry over midnight is split): minutes by stage, minutes by category after its factor, and every tracked minute. An open entry counts up to now.
- `ITimeEntryValidator` checks each entry before it is kept, from any page, the API or a timer: `AddAsync`, `InsertAsync`, `UpdateAsync` and `SwitchAsync` ask every validator, and the first reason refuses the entry with nothing saved. Register one with `services.AddTimeEntryValidator<T>()`; Projects refuses time on the tasks of a closed or cancelled project this way.
- `ITimeEntryRecordOwner` says how time on one kind of record is saved: `FillAsync` gives a new entry the `Source`, the `SourceRef` and anything else the record's module gives its own time, such as a task's work role. It is what an accepted [AI time suggestion](../ai/suggestions.md) asks, so its time counts in the record's totals and reaches the charge resolvers. Register one with `services.AddTimeEntryRecordOwner<T>()`; Tickets and Projects do. Time accepted for a record without an owner is the person's own (`Self`), with the record as its source ref.
- `ITimeEntryObserver` hears about every change after it is saved; the Audit Trail is one.

### Billed time

<YouTube video="invoicing-billing-time-expenses-and-usage" title="Video of billing tracked time on an invoice" start={190} end={227} />

With [Invoicing Billing](invoicing.md#billing-work-and-costs), ended entries can be billed to a customer at an hourly rate. An entry billed on an invoice records it (`TimeEntry.BilledInvoiceId` and `BilledLineId`, set and cleared through `ITimeTrackerService.SetBilledAsync`), and can't be changed or removed until the invoice lets it go; time added over it, such as a ticket's, is refused too, since it would cut the entry in two and leave a piece that isn't marked: the line taken off, the draft deleted or the invoice voided. `TimeEntry.ReleasedUtc` keeps when that was. A clock that syncs other time over it (`SyncAsync`) leaves it as it is too: the rest of the clock's time is kept around it, and a warning is logged.

## Other clocks

Another clock, such as the Workforce time clock, can keep a person's time and show it here:

- **`SyncAsync(TimeEntrySync)`** replaces the entries a clock keeps (`ManagedBy`) for a person over a range with the ones it builds, which it builds under the person's lock so two syncs never write stale time. Entries that didn't change keep their ids. Time kept here, such as a manager's entry, stays, and the clock's entries are cut around it; an entry left open here ends where the clock's next time starts. With `ReplacesRangeOnly`, only the range is rebuilt, for a clock that reads the end of a growing log: its entry running into the range ends at the range's start, or goes on, up to other time or time on an invoice, when the range starts in the same stage. `Overrides` names clocks whose entries are cut around this clock's instead, such as the time clock's work around contact center states.
- **`IExternalTimeClock`** says which people a clock keeps (`FindAsync`) and names a clock by its id (`FindByIdAsync`), with where to open it. For those people, `SwitchAsync` is refused and My Time shows the clock's own buttons through `ExternalTimeClockInfo.ControlsViewComponent` (the Workforce time clock's `TimeClockControls`, with the My Work portal on), or links to it. The Workforce time clock keeps only workers whose team uses a time clock policy. An entry a clock keeps can't be changed or removed here (`UpdateAsync` and `DeleteAsync` are refused); it is corrected in the clock, which syncs it again. Clocking out of an entry started here stays possible.
- `ITimeStageManager` and `ITimeCategoryManager` let other modules set up stages and categories.

## Recipe step

```json
{
  "name": "TimeTracker",
  "Categories": [ { "name": "Payable", "code": "PAY" }, { "name": "Billable" } ],
  "Stages": [ { "name": "Work", "code": "WORK", "categories": [ "Payable", "Billable" ] } ],
  "Entries": [ { "userName": "ana", "stage": "Work", "startUtc": "2026-11-02T14:00:00Z", "endUtc": "2026-11-02T22:00:00Z" } ]
}
```

Categories and stages are matched by name and updated; an entry is skipped when the person already has time then. The deployment step exports the categories and stages and, when asked, the entries of the last days.

## Permissions

| Permission | Allows |
| --- | --- |
| `ManageTimeTrackerSettings` (Manage time stages and categories) | Stages and categories. |
| `ManageTimeEntries` (Edit anyone's time) | Adding, changing and removing anyone's time. |
| `ViewTimeEntries` (View anyone's time and the time report) | The entries list and the report. |
| `TrackOwnTime` (Track one's own time) | My Time: the clock, today and the week. |

Each permission is implied by the one above it.
