# Resource Planning

Demand against capacity for the people who do the work (plan M12): scheduled work from any module, each person's
capacity, allocations of hours, and a planning board under **Workforce**.

| Feature | ID |
| --- | --- |
| Resource Planning | `CrestApps.OrchardCore.ResourcePlanning` |

- **Work item sources:** a module registers an `IWorkItemSource` with `AddWorkItemSource<T>(kind)` in a startup that
  requires this feature. Resource Planning reads work only through `IWorkItemDirectory` and never references the
  modules. Each source decides through its own access service which work the viewer may see; the rest is busy time.
  Projects (`ProjectTask`: assigned tasks and role demands), Tickets (`Ticket`: tickets with a planned start) and
  Dispatch (`ServiceVisit`: scheduled visits) register theirs.

See the Technical Manual page **Resource Planning** and the User Manual page **Plan people's time**.
