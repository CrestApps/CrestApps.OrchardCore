---
sidebar_label: Recurring tickets
title: Recurring Tickets
description: "Recurring Tickets: a ticket template opened on a repeat rule in a time zone, some days ahead, until an end rule, once per occurrence under a lock, with workflow events, recipe and deployment steps and a data set."
user_manual: user-manual/service-desk/recurring-tickets
---

The **Recurring tickets** feature (`CrestApps.OrchardCore.Tickets.Recurring`, depends on Ticket Templates) opens a ticket from a template on a schedule, such as an account's monthly server check. A `RecurringTicketSchedule` is a service desk settings record in the `ServiceDesk` collection, indexed by `RecurringTicketScheduleIndex` (`Enabled`, `NextRunUtc`), with:

| Value | Use |
| --- | --- |
| `TemplateId` | The ticket template each occurrence opens (`ITicketTemplateService.ApplyAsync`, so its child tickets, checklist and starting status come along) |
| `RecurrenceRule`, `StartsOn`, `TimeOfDay`, `TimeZoneId` | An RFC 5545 RRULE read with the Calendars recurrence rule (`CrestApps.OrchardCore.Calendars.Recurrence`, no Calendars feature needed), from the first day at the time of day, in an IANA time zone (the site's when empty, set on save) |
| `AccountId`, `DeskId`, `TeamId`, `AssigneeId` | Where the tickets go; empty desk and team use the template's |
| `LeadDays` | How many days before each occurrence its ticket opens (0 to 365) |
| `EndRule` | `Never`, `OnDate` (with `EndsOn`) or `AfterOccurrences` (with `EndAfterOccurrences`) |
| `WhenPreviousOpen` | `Create` opens the next ticket anyway; `Skip` skips an occurrence while the ticket of the previous one is neither solved nor closed |
| `Enabled` | Whether it opens tickets |
| `NextOccurrence`, `NextRunUtc`, `LastOccurrence`, `LastTicketId`, `OccurrenceCount` | Kept by the schedule: the next occurrence (a wall-clock time of its time zone), when its ticket opens, the last occurrence handled and the ticket it opened |

Occurrences are wall-clock times: 09:00 stays 09:00 across daylight-saving changes, and the instant a ticket opens is the occurrence less the lead days in the schedule's time zone (`RecurringTicketCalendar`). Saving a schedule (`RecurringTicketScheduleHandler`) plans its next occurrence from its rule after its last handled one, so a changed rule takes effect at once and an occurrence already handled is never planned again.

## Running

The **Open recurring tickets** background task (every five minutes, with `BackgroundTaskTelemetry`) calls `IRecurringTicketService.RunDueAsync`, which reads the due schedules from the index and runs each with `RunAsync(scheduleId)`:

1. It takes the distributed lock `recurring-ticket:{scheduleId}` and reads the schedule again inside it; another run holding it means nothing is done.
2. For each occurrence whose ticket is due (at most 50 a run), it records the occurrence on the schedule (`LastOccurrence`, the next occurrence planned) and stages the schedule before opening the ticket. The ticket service commits the schedule's move with the new ticket, so the key of an occurrence (the schedule and its date) opens one ticket at most, after a restart or on another node.
3. The ticket's subject is the template's with the occurrence's date; its channel is `Recurring`.
4. After the work, `IRecurringTicketObserver.CreatedAsync` or `SkippedAsync` is called for each occurrence.

**Open due tickets** in a schedule's row menu runs it at once.

## Pages and permission

**Service desk** → **Recurring tickets** (`Admin/tickets/recurring`) lists the schedules on `<admin-list>` with their next occurrence, and has **Add recurring ticket**, **Edit**, **Delete**, **Copy** (a copy starts off, with no occurrence handled) and **Open due tickets**. The editor has the **General**, **Schedule** (with the next five occurrences), **Tickets** and **Rules** cards. Every page needs **Manage recurring tickets** (`ManageRecurringTickets`, implied by **Manage ticket settings**).

## Workflows, recipes, deployment and data

| Kind | Name |
| --- | --- |
| Workflow events | **Recurring Ticket Schedule Created**, **Updated**, **Deleted** (input `ScheduleId`, `Name`, `TemplateId`, `AccountId`, `Enabled`); **Recurring Ticket Created** and **Recurring Ticket Skipped** (input `ScheduleId`, `Name`, `TicketId`, `Occurrence`) |
| Workflow tasks | **Run Recurring Ticket Schedule** (`RunRecurringTicketScheduleTask`), **Turn Recurring Ticket Schedule On or Off** (`SetRecurringTicketScheduleTask`) |
| Recipe step | `RecurringTicketSchedules` with `Schedules`, matched by id; schema for CrestApps Recipes. The last occurrence handled travels with a schedule, so an imported schedule doesn't open its past occurrences again |
| Deployment step | **Recurring tickets** (`RecurringTicketSchedulesDeploymentStep`) |
| Data set | `RecurringTicketSchedules` in the **Tickets** data source, for readers with **Manage recurring tickets** |

```json
{
  "name": "RecurringTicketSchedules",
  "Schedules": [
    {
      "Name": "Monthly server check",
      "TemplateId": "<a template id>",
      "RecurrenceRule": "FREQ=MONTHLY;BYMONTHDAY=1",
      "StartsOn": "2027-01-01",
      "TimeOfDay": "09:00:00",
      "TimeZoneId": "America/New_York",
      "LeadDays": 2,
      "WhenPreviousOpen": "Skip"
    }
  ]
}
```
