# Projects

Fixed-scope work for customers, planned and delivered: projects with phases, tasks, dependencies and milestones, a
critical path schedule on a Business Hours calendar with a read-only Gantt chart, project types and templates made of
work roles, budgets with actuals from approved time at cost, baselines, change orders approved through Approvals, a task
board, and milestone billing through the project's agreement.

| Feature | ID |
| --- | --- |
| Projects | `CrestApps.OrchardCore.Projects` |
| Project Templates | `CrestApps.OrchardCore.Projects.Templates` |
| Project Billing | `CrestApps.OrchardCore.Projects.Billing` |
| Projects API | `CrestApps.OrchardCore.Projects.Api` |

- **Menu:** a top-level **Projects** menu (All Projects, Project Types, Project Templates).
- **Records:** `Project` (phases, team, budget lines and baselines inside the document), `ProjectTask` (each its own
  document), `ProjectType`, `ProjectTemplate`, `ChangeOrder`, in the `Projects` collection.
- **Scope:** `IProjectAccessService` (every project with `ViewAllProjects`; the projects one manages or is on the team of
  with `ViewOwnProjects`); money with `ViewProjectFinancials`.
- **Scheduler:** the pure `IProjectScheduler` (FS, SS, FF, SF, lags, pins, phase rollups, cycle refusal) and
  `IProjectScheduleService`, which recalculates under the project's lock, on fresh copies, and saves only the tasks
  that changed before the lock is released. Every change of a project under its lock goes through the shared
  `LockedChanges.ChangeLockedAsync` of `CrestApps.OrchardCore.YesSql.Core`.
- **Extension points:** `IProjectCostSource`, `IProjectCloseCheck`, `IProjectObserver`, `IChangeOrderDecisionCheck`.
- **References, time and decisions:** a project's changed account and agreement are ones the person may view, and the
  agreement is its account's; the people of a project log time on its tasks; a pending approval request holds a change
  order's decision on every path.
- **API:** `api/projects/v1` (Projects API feature): list, get, create and change projects; list, get, add and change
  their tasks and move them through their statuses; and the time on a project's tasks. Scoped by
  `IProjectAccessService`, writes through `IProjectService` and `IProjectTaskService`, money only with
  `ViewProjectFinancials`.
- **Webhooks:** with Webhooks on, `project.created`, `project.status_changed`, `project.task.status_changed`,
  `project.task.rescheduled`, `project.milestone.achieved`, `project.budget.threshold_reached`,
  `project.change_order.approved` and `project.closed`, raised from the project observers; payloads carry no money.
- **Integrations:** Boards (task board), Time Tracker (time on tasks, charge resolver, cost of approved time, project
  manager approver rule), Agreements (charging and milestone billing), Rates (project scope), Approvals (change orders),
  Estimates (quote labor section to project), Timeline and Attachments, record links, recipes, deployments, workflows
  and the Projects report data source.

See the Technical Manual page **Projects** and the User Manual page **Plan and deliver projects**.
