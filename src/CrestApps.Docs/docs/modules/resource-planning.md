---
sidebar_label: Resource Planning
title: Resource Planning
description: Demand against capacity for the people who do the work - work item sources, capacity from contracts, shifts, time off, holidays and absences, soft and hard allocations, and the planning board.
user_manual:
  - user-manual/workforce/resource-planning
---

| Feature | Feature ID | What it adds |
| --- | --- | --- |
| **Resource planning** | `CrestApps.OrchardCore.ResourcePlanning` | Work item sources, the capacity service, capacity profiles, allocations, the planning board, the **Resource planning**, **Allocations** and **Capacity profiles** items of the **Workforce** menu, **Settings** → **Resource planning**, recipe and deployment steps, workflow events and tasks, and the Resource Planning report data source. Depends on Staff, Workforce, Business Hours and Resources. |

Resource Planning is the building block that shows and balances demand (hours of work by person and work role) against capacity (working time less absences) over days to months. Its contracts are in `CrestApps.OrchardCore.ResourcePlanning.Abstractions`, its calculator, stores and services in `CrestApps.OrchardCore.ResourcePlanning.Core`. It reads the work of other modules only through work item sources, and the working time of people only through Staff, Workforce, Business Hours and Calendars; it copies none of them.

## Work item sources

A module registers the scheduled work it owns with `AddWorkItemSource<T>(kind)` in a startup that requires `ResourcePlanningConstants.Features.ResourcePlanning`. An `IWorkItemSource` returns `WorkItemSummary` records for the people a `WorkItemQuery` names over a period (and the role demands when asked):

| Member | Meaning |
| --- | --- |
| `Item` | The record, as a `RecordRef`. |
| `Number`, `Title`, `Url`, `AccountId`, `Parent`, `ParentTitle` | What the viewer reads; all cleared when the viewer may not see the work (`Mask()`). |
| `Assignees` | The people the work is assigned to; a source that knows only a user leaves the staff member empty and `IWorkItemDirectory` fills it in. |
| `WorkRoleId` | The work role it needs. Unassigned work with a role is a role demand (`IsRoleDemand`). |
| `StartUtc`, `EndUtc`, `EffortMinutes` | When it is planned and the effort left, spread over the person's working days of the range. |
| `Status` | `Planned`, `InProgress`, `Done` or `Cancelled`. |
| `CanView` | Whether the viewer may see it. A source decides it through its own access rule; the directory masks again whatever a source marks as not visible. |

A source may also assign its work (`AssignAsync`, used when a role demand is filled) and name the kind of record its work belongs to (`ParentKind`, such as `Project`), which the board offers as a filter.

| Source | Module | Kind | Work | Visible to |
| --- | --- | --- | --- | --- |
| `ProjectTaskWorkItemSource` | Projects | `ProjectTask` | Scheduled tasks assigned to people, and role demands (tasks with a work role and no assignee). Effort is the estimate until the task starts, then what remains. | `IProjectAccessService` |
| `TicketWorkItemSource` | Tickets | `Ticket` | Open tickets assigned to people with a planned start (`EstimatedStartUtc`), taking their estimate from it. The ticket index has `EstimatedStartUtc` and `EstimatedEndUtc` columns for it. | `TicketScopeFilter` of the viewer's ticket scope |
| `ServiceVisitWorkItemSource` | Dispatch | `ServiceVisit` | Scheduled visits of the workers, their job and travel time. Dispatch keeps its own minute-level assignment. | `ViewDispatch` |

Each of these modules also releases the allocations of work that no longer needs anyone (`IAllocationService.ReleaseForWorkItemAsync`): a task completed, cancelled or deleted and every task of a cancelled or closed project (whose open tasks also take nobody's capacity: the project task source leaves them off the board and counts no effort for them); a ticket solved, closed, merged or deleted; a visit completed, ended incomplete or canceled.

## Capacity

`ICapacityService.GetCapacityAsync(staffMemberIds, from, to, options)` returns a `PersonCapacity` per person: their `CapacityCell`s (`Date`, `CapacityMinutes`, `DemandMinutes`, `HardDemandMinutes`, `IsWorkingDay`), the demand it counted and the work assigned to them. It is computed on read.

Each person's `CapacityInput` starts from their `CapacityProfile` (contract by the day, by the week, or a weekly shift pattern), else their Staff contract (`ContractedHoursPerWeek` over the site's work days), else the site's default day (**Settings** → **Resource planning**). Then every `ICapacityInputSource` (`AddCapacityInputSource<T>()`) adds to it, in `Order`:

| Source | Adds |
| --- | --- |
| `WorkforceShiftCapacitySource` | Published Workforce shifts (`IShiftService`), less their break and meal segments, replacing the contract when the profile's source is **Automatic** and the person has shifts in the range, or always with **Workforce shifts**. |
| `WorkforceTimeOffCapacitySource` | Approved Workforce time off: whole days, or the hours of a partial day. With Workforce Time Off on. |
| `HolidayCapacitySource` | The closed dates of the person's Business Hours schedule (the profile's, else the site's). |
| `CalendarAbsenceCapacitySource` | Events of a type that marks an absence on the person's own calendars or that they attend and haven't declined: all-day events take the whole date, others their time. |

`CapacityCalculator` is pure and reproduces the golden fixture `tests/fixtures/psa/resource-planning/capacity.json`:

- days are the person's local dates; a contract gives fixed minutes on each work day whatever daylight saving does; a weekly contract is split over the work days, the remainder a minute at a time to the earliest days of the week;
- a shift lasts the real time between its local start and end less its break, and belongs to the date it starts on; a skipped local time moves forward by the gap and a repeated one is the earlier;
- a holiday, a whole-day absence or a day of time off sets the date to 0; timed absences, merged, take their overlap with the date's shifts or with a contract day that starts at 09:00; partial absences take their minutes; a date never goes below 0;
- a working day has scheduled work and is not a holiday; time off doesn't change that, so demand stays and shows as over-allocation;
- minutes per day apply on each working day of an allocation; total minutes are spread over the working days of its whole range, the first days taking a minute more;
- utilization is demand over capacity in percent, 2 places, midpoint away from zero, or none without capacity.

It refuses an input with one of `ResourcePlanningConstants.CapacityErrors`: `capacity-source`, `negative-minutes`, `invalid-shift`, `overlapping-shifts`, `allocation-amount`, `non-positive-allocation`, `end-before-start`, `no-working-days`.

Demand is the person's active allocations and, with `CapacityOptions.IncludeWorkItems`, the work assigned to them that no allocation of theirs covers (counted as confirmed, spread over its dates).

## Allocations

`Allocation` is a catalog record in the `ResourcePlanning` collection: the work (`RecordRef`, or none to hold time), the staff member or the work role, the first and last date, minutes per day or total minutes, `Kind` (`Soft`, `Hard`), `Status` (`Active`, `Released`), the override reason, the conflict flag and an idempotency key. `AllocationIndex` keeps the staff member, work role, work item, dates, kind, status, conflict and key.

`IAllocationService` books, changes and releases allocations under the lock of each person (or work role) it touches, in a fixed order, through `LockedChanges.ChangeLockedAsync` of `CrestApps.OrchardCore.YesSql.Core`: it reads the allocations fresh inside the lock and commits before the lock is released, so two planners booking the same hours at once can't both be confirmed:

- a **hard** booking or change that takes the person over capacity on any of its dates (counting only confirmed hours) needs `OverrideOverallocation` and a reason, else it is refused with `RequiresOverride`;
- booking again with the same idempotency key returns the first booking;
- `AssignWorkItem` gives the work to the person through its source, so a role demand is filled and the task assignment follows;
- `ReevaluateAsync` looks again at a person's confirmed hours after their capacity changed: Workforce time off that is approved or cancelled marks the allocations on dates now over capacity as conflicts and raises `OverallocationDetected`;
- a `null` actor is the site itself (workflow tasks), which no permission limits.

`IResourcePlanningObserver` (`AddResourcePlanningObserver<T>()`) hears of bookings, changes, releases and over-allocation.

## Who sees what

`IResourcePlanningAccessService` is the scope of every page, list and data set; `AllocationScopeFilter.ToPredicate(scope)` applies it in SQL:

| Permission | Lets a user |
| --- | --- |
| `ViewResourcePlans` | See their own plan and the plans of the people they manage through Staff (`IStaffScopeService`: their reports and the members of the teams they manage). |
| `ViewAllResourcePlans` | See everybody's plan. |
| `ManageAllocations` | Book, change and release the allocations of the people they see. |
| `OverrideOverallocation` | Book confirmed hours over a person's capacity, with a reason. |
| `ManageCapacityProfiles` | Manage capacity profiles and the settings. |

Bookings of a work role nobody fills yet are seen by anyone who may see plans. The isolation harness has probes for the allocations list and data set.

## The planning board

**Workforce** → **Resource planning** (`ResourcePlanningBoardService`) shows the people the viewer may see, narrowed by team, skill (holders through `ISkillAssignmentService`), default work role (`StaffWorkRole`, when Rates is on), account and parent record, by day, week or month over up to 26 weeks. Each cell sums the person's capacity and demand and lists the work behind it, masked as busy where the viewer may not see it. The role demand rows show the work that needs a role nobody fills yet, spread over the site's work days, with a link to book someone. The board for 200 people over 12 weeks is measured against the 1.5-second budget (`ResourcePlanningBoardTests.Board_200PeopleTwelveWeeks_WithinBudget`).

## Data portability, workflows and reports

| Piece | Name |
| --- | --- |
| Recipe and deployment steps | `CapacityProfiles` (matched by id, else staff member) and `Allocations` (matched by id, else idempotency key, written as they are), with CrestApps Recipes schemas |
| Workflow events | Capacity Profile Changed, Allocation Booked, Allocation Changed, Allocation Released, Allocation Deleted, Overallocation Detected |
| Workflow tasks | Set Capacity Contract, Book Allocation, Move Allocation, Confirm Allocation, Release Allocation |
| Report data source | **Resource planning**: **Allocations** (indexed, scoped) and **Capacity by day** (one row per person and day: capacity, demand, confirmed hours, utilization, over capacity; at most 92 days, the next four weeks by default) |

## Audit Trail

With Orchard Core's Audit Trail on, the **Resource planning** category records allocations booked (with an override's reason), changed (with what changed), released and removed.
