# Resource Planning

Demand against capacity for the people who do the work (plan M12): scheduled work from any module, each person's
capacity, allocations of hours, and a planning board under **Workforce**.

| Feature | ID |
| --- | --- |
| Resource Planning | `CrestApps.OrchardCore.ResourcePlanning` |

- **Menu:** **Workforce** → **Resource Planning** (the board), **Allocations**, **Capacity Profiles**; **Settings** →
  **Resource Planning** for the defaults.
- **Work item sources:** a module registers an `IWorkItemSource` with `AddWorkItemSource<T>(kind)` in a startup that
  requires this feature. Resource Planning reads work only through `IWorkItemDirectory` and never references the
  modules. Each source decides through its own access service which work the viewer may see; the rest is busy time.
  Projects (`ProjectTask`: assigned tasks and role demands), Tickets (`Ticket`: tickets with a planned start) and
  Dispatch (`ServiceVisit`: scheduled visits) register theirs, and release the allocations of work that is cancelled
  or done.
- **Capacity:** `ICapacityService` and the pure `CapacityCalculator` (it reproduces the golden fixture
  `tests/fixtures/psa/resource-planning/capacity.json`): a person's capacity profile, Staff contract or the site's
  default day, published Workforce shifts, less Business Hours holidays, approved Workforce time off and calendar
  absences, each read through an `ICapacityInputSource`.
- **Records:** `CapacityProfile` and `Allocation` (soft or hard, by the day or in all, of a person or a work role), in
  the `ResourcePlanning` collection. `IAllocationService` books, changes and releases them under the person's lock and
  commits before releasing it (`LockedChanges.ChangeLockedAsync`); a
  hard booking over capacity needs `OverrideOverallocation` and a reason; approving time off looks again at the
  person's confirmed hours.
- **Scope:** `IResourcePlanningAccessService` (everybody with `ViewAllResourcePlans`; one's own plan and the people one
  manages through Staff with `ViewResourcePlans`) and `AllocationScopeFilter`.
- **Integrations:** recipe and deployment steps (`CapacityProfiles`, `Allocations`), workflow events and tasks, and the
  **Resource Planning** report data source (allocations, capacity by day).

See the Technical Manual page **Resource Planning** and the User Manual page **Plan people's time**.
