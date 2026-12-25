---
name: crestapps-work-item-source
description: >
  Skill for making a module's scheduled work count in CrestApps.OrchardCore Resource Planning
  (CrestApps.OrchardCore.ResourcePlanning, Abstractions and Core): registering an IWorkItemSource with
  services.AddWorkItemSource<T>(kind) in a startup that requires the Resource Planning feature, returning
  WorkItemSummary records for the people of a WorkItemQuery (assignees, work role, planned start and end, effort,
  status), masking what the viewer may not see through the module's own access rule, role demands, AssignAsync for
  filling them, ParentKind for the board's filter, releasing allocations of cancelled or done work with
  IAllocationService.ReleaseForWorkItemAsync from the module's observers, and adding to people's capacity with an
  ICapacityInputSource. Use this skill whenever the request is to "show <records> on the resource planning board",
  "count <records> as demand", "plan people for <records>" or integrate a module with Resource Planning.
license: Apache-2.0
metadata:
  author: CrestApps Team
  version: "1.0"
---

# Making a module's work count in Resource Planning

Resource Planning shows demand (hours of work) against capacity (working time less absences) for each person. It
never reads another module's records: the module that owns the work registers a **work item source**, and the module
that knows people's time registers a **capacity input source**. Resource Planning works with none registered.

## 1. The source

Put the source in the module that owns the work, referencing only `CrestApps.OrchardCore.ResourcePlanning.Abstractions`
(never the Resource Planning module or its Core), in a startup that requires the feature:

```csharp
[RequireFeatures(ResourcePlanningConstants.Features.ResourcePlanning)]
public sealed class ResourcePlanningStartup : StartupBase
{
    public override void ConfigureServices(IServiceCollection services)
    {
        services.AddWorkItemSource<OrderWorkItemSource>(OrdersConstants.RecordKind);
    }
}
```

The kind is the `RecordRef.Kind` of your records, the same one your `IRecordSource` uses.

## 2. What `ListAsync` returns

`ListAsync(WorkItemQuery query, ClaimsPrincipal viewer, ...)` returns the work of `query.People` that overlaps
`query.FromUtc` to `query.ToUtc`, and, when `query.IncludeRoleDemands` is set, the unassigned work that needs a work
role (narrowed to `query.WorkRoleIds` when given). Honor `query.AccountId` and `query.Parent`; return nothing when you
can't. Read your own index in SQL, bounded by `ResourcePlanningConstants.MaxWorkItems`; never load every record.

| Field | Fill with |
| --- | --- |
| `Item` | `new RecordRef(Kind, id)` |
| `Number`, `Title`, `Url` (`~/Admin/...`), `AccountId`, `Parent`, `ParentTitle` | What the viewer reads |
| `Assignees` | `new WorkItemPerson(staffMemberId, userId)`; leave the staff member empty when you know only the user (the directory fills it in, or use the query's people) |
| `WorkRoleId` | The role the work needs; no assignees plus a role makes it a role demand |
| `StartUtc`, `EndUtc` | The planned dates |
| `EffortMinutes` | The effort still to do; Resource Planning spreads it over the person's working days of the range |
| `Status` | `Planned`, `InProgress`, `Done`, `Cancelled`; leave done and cancelled work out unless `query.IncludeClosed` |
| `CanView` | Your own access rule (the record family's scope filter); a summary the viewer may not see is returned with `summary.Mask()` so it still counts as busy time |

A `null` viewer is a background check: return every item masked. `GetAsync(ids, viewer)` returns summaries by id;
`SearchAsync(text, viewer, take)` returns open work the viewer may see, for the allocation editor. Implement
`AssignAsync(id, person, actor)` through your module's own service, checking the actor may, so filling a role demand
assigns the work. Set `ParentKind` and `ParentDisplayName` when your work belongs to a record (such as a project) the
board should filter by.

## 3. Release allocations of finished work

From your module's observer, after the change is saved, release the allocations of work that no longer needs anyone:

```csharp
await _allocations.ReleaseForWorkItemAsync(new RecordRef(Kind, id), S["The order was cancelled."], cancellationToken);
```

It is idempotent: already released allocations are left as they are.

## 4. Capacity

A module that knows when people can't work registers an `ICapacityInputSource` with
`services.AddCapacityInputSource<T>()`: below `Order` 100 to set working time (as Workforce shifts do), from 100 to take
it away (holidays, time off, absences) by adding to each `CapacityPerson.Input`: `Holidays`, `TimeOff` (whole days) or
`Absences` (a date, minutes of a date, or a UTC span). Never count capacity yourself; the calculator does, in the
person's time zone.

## Pitfalls

- Never reference another module's Core or index from a source; read your own module's index only.
- Never filter after loading for access: work the viewer may not see must still be returned, masked.
- Effort is minutes of work, not elapsed time; a two-day task of 16 hours is 960 minutes over two working days.
