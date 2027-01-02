---
sidebar_label: Projects
title: Projects
description: Projects with phases, tasks, dependencies and milestones, a critical path schedule on a Business Hours calendar, templates, budgets with actuals, baselines, change orders and milestone billing.
user_manual:
  - user-manual/projects
---

| Feature | Feature ID | What it adds |
| --- | --- | --- |
| **Projects** | `CrestApps.OrchardCore.Projects` | Projects, phases, tasks and milestones, project types, the scheduler, budgets, baselines, change orders, the **Projects** menu, the task board source, the Time Tracker charge resolver and cost source hooks, recipe and deployment steps, workflow events and tasks, and the Projects report data source. |
| **Project templates** | `CrestApps.OrchardCore.Projects.Templates` | Project templates, projects made from them, and the Estimates conversion target that turns an accepted quote's labor section into a project. |
| **Project Billing** | `CrestApps.OrchardCore.Projects.Billing` | Bills a fixed-price project's milestones through its agreement and keeps a project with billable milestones not invoiced from closing without a reason. Depends on [Agreement Billing](agreements-invoicing.md). |
| **Projects API** | `CrestApps.OrchardCore.Projects.Api` | The JSON API `api/projects/v1`: projects, their tasks and the time on them, with the caller's project scope. |

Projects is the building block for fixed-scope work. Its contracts are in `CrestApps.OrchardCore.Projects.Abstractions`, its stores, scheduler and commands in `CrestApps.OrchardCore.Projects.Core`.

## Records

| Record | Kept as | Notes |
| --- | --- | --- |
| `Project` | Catalog document, collection `Projects`, number `PRJ-00001` | Holds its phases (at most 50, nested at most 5 deep), team, budget lines, budget threshold and baselines (at most 10), because they are few and edited with the project. |
| `ProjectTask` | Its own catalog document, number `T-00001` | A task, or a milestone when `DurationMinutes` is 0. Dependencies (`FinishToStart`, `StartToStart`, `FinishToFinish`, `StartToFinish`, lag in working minutes, negative for a lead) live on the successor. Each task is its own document so two people can change two tasks of a project at the same time. |
| `ProjectType` | Catalog document | A kind of project with its default template and billing method. |
| `ProjectTemplate` | Catalog document | Phases, tasks that name the work role they need (never a person), dependencies and budget lines. |
| `ChangeOrder` | Catalog document, number `CO-00001` | Draft, Submitted, Approved or Rejected, Applied. |

The project life cycle is Planning → Active ⇄ OnHold → Completed → Closed, with Cancelled from Planning, Active or OnHold (`ProjectLifecycle`). A task is NotStarted, InProgress, Blocked, Completed or Cancelled; tasks of a closed or cancelled project can't be added or changed. A phase can be marked completed only when every task under it is completed or cancelled. A task with costs on the project or time logged on it, approved or not, can't be deleted (cancel it instead); `IProjectService.DeleteAsync` deletes a project still in Planning, or Cancelled, with its tasks and change orders, unless it or one of its tasks has costs or logged time. A pin before the project's start is refused when the task is saved.

## Who sees what

`IProjectAccessService` is the scope filter of every list, data set, board, record source, timeline and attachment check:

| Permission | Lets a user |
| --- | --- |
| `ViewAllProjects` | See every project. |
| `ViewOwnProjects` | See the projects they manage or are on the team of (the `ProjectMemberIndex` rows). |
| `ManageProjects` | Change the projects they see (the manager of a project changes it with `ViewOwnProjects`). A changed account or agreement must be one they may view. |
| `ManageProjectTemplates` | Manage project types and templates. |
| `ApproveChangeOrders` | Approve or reject change orders on the projects they see, except the ones they wrote, submitted or last changed the figures of. |
| `ViewProjectFinancials` | See and edit budget amounts, actuals, forecasts and change order amounts. |
| `TrackOwnTime` (Time Tracker) | Log time on a task of an open project they see, as the task's assignee, one of the team or the manager, in a stage people choose for themselves. |

The project editor and `api/projects/v1` check a changed account and agreement in the same way: the person may view each one, the account is of an account content type, and the refusal is the same for a record that doesn't exist. With Agreements on, a project can be charged only to an agreement of its own account, whoever saves it (`ProjectAgreementHandler`); the editor, the API, recipes and the services all validate through it.

## The scheduler

`IProjectScheduler` is pure: it takes a `ScheduleNetwork` (start day, `HoursSchedule`, phases and tasks) and returns each task's early start and finish, total slack and critical flag, pin conflicts and phase rollups, or refuses the network with one of `ProjectsConstants.ScheduleErrors` (`cycle`, `pin-before-project-start`, `negative-duration`, `unknown-predecessor`, `duplicate-task-id`, `unknown-dependency-type`). Working minutes are numbered from the first working minute of the start day:

- forward pass in dependency order: a task starts at the largest of the project start and each link's bound (FS `EF(a) + lag`, SS `ES(a) + lag`, FF `EF(a) + lag - d`, SF `ES(a) + lag - d`);
- a pinned task starts at its pin, moved to the next working minute, and is flagged when its links would have it start later;
- backward pass from the project finish; total slack is late start minus early start, and a task with none is critical;
- a start shows the start of its first working minute, a finish the end of its last; a milestone shows its point as a finish, except at the project start.

The calendar is the project's Business Hours schedule (its weekly windows, closed dates and special hours, in local wall time of its time zone), or Monday to Friday, 09:00 to 17:00 in the site's time zone when it has none or its week is never open. Its hours are read with `HoursScheduleEvaluator`, as everywhere else, so a night shift from 22:00 to 06:00 counts all eight hours. The scheduler reproduces the golden networks in `tests/fixtures/psa/projects/networks/`.

`IProjectScheduleService.RecalculateAsync` runs under the project's lock (`Projects.Project.{id}`): it reads the project and its tasks fresh from the database, schedules them, saves only the tasks whose dates, slack or flags changed and the phase rollups, commits before the lock is released, then tells `IProjectObserver.OnTaskRescheduledAsync`. A task command commits its task under the same lock, so a recalculation never writes over a task someone else just changed. Task commands recalculate after they save. A cancelled task takes no time but keeps its links.

## Budgets, actuals and change orders

`IProjectBudgetService.GetSummaryAsync` adds up the budget lines and the costs every `IProjectCostSource` gives (costs in another currency than the project's are counted apart). The **Projects** data source publishes the same summary as the `ProjectBudgets` data set, one row per project the reader may see, with `ViewProjectFinancials`: the budgeted hours and amount, the actual hours and cost, the forecast at completion and the percent used, as of now. [Professional Services Analytics](./professional-services-analytics.md) reads it. Time Tracker's Time Approval feature registers the time source: approved and posted time on the project's tasks at the cost rate of its rate snapshot, else the cost rate `IRateResolver` gives. `CheckThresholdsAsync` tells `IProjectObserver.OnBudgetThresholdReachedAsync` once per threshold (the project's percent, then 100%); it runs after a time approval is approved or posted.

`IChangeOrderService` submits a draft (with Approvals on, an approval request of type `ChangeOrder`, with the amount as its condition), approves it (adding a budget line marked with the change order once, under the project's lock) or rejects it. While an approval request is pending (`ChangeOrderPendingApprovalCheck`, an `IChangeOrderDecisionCheck`), only its approvers decide: `ApproveAsync` and `RejectAsync` refuse on the project's page, in the portal and in the **Decide Change Order** workflow task, whoever asks. Nobody decides their own figures: the service refuses the person who wrote the change order (`OwnerId`), who last changed its effort or amount (`FiguresChangedByUserId`, set by `ChangeOrderExtensions.SetFigures`) or who submitted it (`SubmittedByUserId`), so the page, the portal and Approvals are all held to it. A caller passes the user id of the person who decides; pass `null` only for a workflow. `SubmitAsync` first asks every `IChangeOrderSubmitCheck`: with Approvals on, `ChangeOrderApproversCheck` keeps a change order a draft when its policy leaves a stage nobody but those people can approve. `GetDecisionBlockerAsync` says why a person can't decide now, so a page can show it instead of the buttons. A withdrawn request returns the submission it asked about to draft in the same commit, so it can be changed and submitted again; a request of an earlier submission, or of a change order already decided, changes nothing. Every change of a project under its lock (status, close, baseline, budget thresholds, change orders, schedule, the project editor) goes through `LockedChanges.ChangeLockedAsync` of `CrestApps.OrchardCore.YesSql.Core`: it reads the project fresh and commits before the lock is released, so two change orders approved at once both add their line. The project editor keeps a change order's budget line as stored: it is shown read-only and a form opened before the change order was approved can't drop it. Approving in Approvals approves the change order after the decision is saved.

Closing or cancelling a project returns its submitted change orders to draft in the same commit, and withdraws their approval requests (`EndedProjectApprovalObserver`): the change orders of an ended project can't move.

## Extension points

| Extension point | Register with | Use |
| --- | --- | --- |
| `IProjectCostSource` | `services.AddProjectCostSource<T>()` | Actual costs of a project's work. |
| `IProjectCloseCheck` | `services.AddProjectCloseCheck<T>()` | What keeps a project from closing; closing needs a reason, kept on the project, to pass over the blockers. Built in: open tasks; with Time Tracker, time not approved; with Project Billing, billable milestones not invoiced. |
| `IProjectUsage` | `services.AddProjectUsage<T>()` | Why a module's records still need a project or a task, which then isn't deleted. Built in, with Time Tracker: time logged on it. |
| `IChangeOrderDecisionCheck` | `services.AddChangeOrderDecisionCheck<T>()` | What decides a submitted change order before anyone here may. It is asked under the project's lock before each approval and rejection. Built in, with Approvals on: a pending approval request. |
| `IChangeOrderSubmitCheck` | `services.AddChangeOrderSubmitCheck<T>()` | What keeps a draft change order from being submitted. It is asked under the project's lock, before the change order moves. Built in, with Approvals on: an approval policy that leaves nobody to decide it. |
| `IProjectObserver` | `services.AddProjectObserver<T>()` | Created, status changed, closed, task status changed, rescheduled, milestone achieved, budget threshold, baseline captured, change order changed. |

Projects also registers record sources `Project` and `ProjectTask` (so tickets can link to tasks), timeline and attachment access for `Project`, the Rates scope `Project`, the board source `ProjectTask`, the Time Tracker charge resolver (time on a project or a task of it is charged to the project's agreement, else to the agreement `IAgreementCoverageService` finds for the account; an agreement of another account, which a project saved before `ProjectAgreementHandler` may still have, is passed over), and with Time Approval the project-manager approver rule (`ITimeApprovalApproverSource`). Time logged on a task has source `ProjectTask` and source ref `ProjectTask:{taskId}` (`ProjectTime`); its `ITimeEntryValidator` refuses such time on a closed or cancelled project wherever it is entered (the task's Log Time page, My Week, the timesheet or the API).

## Templates and quotes

`IProjectTemplateService.CreateProjectAsync` copies a template's phases, tasks, dependencies and budget under new ids and schedules the project. With Estimates on, the `Project` conversion target turns an accepted estimate's section of `Labor` lines into a project: from the template named like the section when there is one, else one task per labor line with its work role and hours, and the labor at cost as the budget. The project is billed at a **Fixed price**, because the estimate's invoice already bills the labor; choose another billing method on the project when its time and expenses are billed on top. A project drafted by AI from an estimate starts the same way. Invoicing runs it once per estimate and section. Each section becomes a project of its own, once: the project keeps the section's id (`EstimateSectionId`), so two sections with the same title make two projects.

## Time billing

With Time Tracker on, approved time on a project or its tasks is billed as the project is: by **Time and materials** or from a **Retainer** to its agreement or else to its account; time on a **Fixed price** or non-billable project, or on a project of no account, is never billed, by approval or by hand, and uses no agreement hours. The billing method is read when the time is billed, so changing it also applies to time logged before and not billed yet.

## Milestone billing

With **Project Billing** on, achieving a milestone marked to bill, on a fixed-price project with an agreement, marks billable the agreement milestone whose `DueOn` names it (`ProjectTask:{taskId}`, through `IAgreementMilestoneService`), and [Agreement Billing](agreements-invoicing.md) puts it on an invoice, once. Projects makes no charge of its own. If marking it fails (such as while the agreement is busy), the close check `ProjectUnbilledCloseCheck` reports the achieved milestone as not billed and tries again after the check, so the project doesn't close with the milestone unbilled.

Moving a completed milestone back to another status takes the achievement back: `AchievedUtc` is cleared, and the agreement milestone is pending again (`IAgreementMilestoneService.ReopenAsync`), so it isn't invoiced until the milestone is achieved again. The workflows, the webhooks and `IProjectObserver.OnMilestoneAchievedAsync` hear of a milestone's first achievement only (`WasAchievedBefore`); what follows whether it is achieved uses `OnTaskStatusChangedAsync`. One that is on an invoice already stays billed; credit or void that invoice instead. A reopened task also has the remaining effort it had when it was completed (`RemainingWhenCompletedMinutes`), else its estimate, so the forecast counts it again.

## Recipes, deployments, workflows and reports

Recipe and deployment steps: `ProjectTypes`, `ProjectTemplates`, `Projects` (with phases, team, budget lines and baselines), `ProjectTasks` (the schedule of each project is worked out after the step) and `ChangeOrders`, each with its CrestApps Recipes schema. The `ProfessionalServices` recipe creates the **Customer onboarding** and **Migration** types and templates.

Workflow events: Project Created, Updated, Deleted, Status Changed and Closed; Project Task Created, Updated, Deleted, Status Changed and Rescheduled; Milestone Achieved; Budget Threshold Reached; Baseline Captured; Change Order Changed and Approved; Project Type Changed; Project Template Changed. Tasks: Change Project Status, Recalculate Project Schedule, Add Project Task, Set Project Task Status, Achieve Milestone, Capture Baseline, Submit Change Order, Decide Change Order, Create Project From Template, Set Project Type Active, Set Project Template Active.

The **Projects** report data source has the data sets **Projects**, **Project tasks**, **Change orders** and **Project budgets**; the budgets need `ViewProjectFinancials`, and every data set reads only the projects the reader may see.

## API

The **Projects API** feature maps `api/projects/v1` with Orchard Core's `Api` authentication scheme (a bearer token). Every call is narrowed to the projects the caller may see through `IProjectAccessService`, as the pages are: a project out of scope is answered `404`. Writes go through `IProjectService` and `IProjectTaskService`, so the project's lock, rules and life cycles apply and the observers (workflows, webhooks, audit trail) hear of them. `POST` endpoints take an `Idempotency-Key` header, so sending one again returns the first answer. Errors are problem details; a refused value or rule is a `400` validation problem with the reason. Enable OpenAPI to document the endpoints.

| Endpoint | Does | Needs |
| --- | --- | --- |
| `GET projects` | Lists projects, newest first: `q` (number or name), `status`, `accountId`, `manager` (`me` or a user id), `skip`, `take` (at most 200) | `ViewOwnProjects` or `ViewAllProjects` |
| `GET projects/{id}` | A project by its id or number, with its phases, team and schedule | View |
| `POST projects` | Creates a project in Planning: `name`, `description`, `typeId`, `accountId`, `startDate` and `targetEndDate` (`yyyy-MM-dd`), `hoursScheduleId`, `managerUserId` (the caller when left out), `team`, `agreementId`, `currency`, `billingMethod`, and `templateId` to copy a template (Project templates) | `ManageProjects` |
| `PATCH projects/{id}` | Changes the values above and `health`, `healthComment`; `status` moves it through its life cycle, and `Closed` takes the close checks unless `closeOverrideReason` is given. The values and the status are saved together: a refused move saves nothing. A value left out is kept; an empty text clears an optional value | Edit (the manager, or `ManageProjects`) |
| `GET projects/{id}/time` | The time on the project's tasks from Time Tracker: estimate, remaining, logged and approved minutes per task and in all, running timers and the budget's hours | View |
| `GET projects/{id}/tasks` | The project's tasks and milestones in their order | View |
| `GET projects/{id}/tasks/{taskId}` | A task by its id or number | View |
| `POST projects/{id}/tasks` | Adds a task: `title`, `description`, `phaseId`, `assigneeUserId`, `workRoleId`, `skillRequirements`, `milestone`, `durationMinutes` (480 when left out), `estimateMinutes`, `billingTrigger`, `pinnedStart` (ISO 8601), `dependencies` (`predecessorTaskId`, `type`, `lagMinutes`), `order`; the schedule is worked out again | Edit |
| `PATCH projects/{id}/tasks/{taskId}` | Changes those values and `remainingMinutes`; `dependencies` replaces the task's links | Edit |
| `POST projects/{id}/tasks/{taskId}/status` | Moves a task to `NotStarted`, `InProgress`, `Blocked`, `Completed` or `Cancelled`; completing a milestone achieves it | The assignee, or edit |

Money is in the answers only for callers with `ViewProjectFinancials` on the project: a project's `budget` (lines, planned hours and amount, threshold) and the time summary's `approvedLaborCost` are `null` for everyone else. Budget lines change through change orders, never through the API.

## Webhooks

With Webhooks on, subscribers can choose these events under **Projects**. Each is raised from the project observers, so a change made on the pages, over the API, by a workflow or by an AI tool sends the same event. The payload is the project as the API gives it to a caller who may not see money (`budget` is `null`), with the record the event is about. Budgets, costs and change order amounts never leave the site in a webhook.

| Event | When | `data` |
| --- | --- | --- |
| `project.created` | A project is created | `project` |
| `project.status_changed` | A project moves to another status, closing included | `project`, `previousStatus` |
| `project.task.status_changed` | A task moves to another status | `project`, `task`, `previousStatus` |
| `project.task.rescheduled` | A recalculation moves the dates of a task that was already scheduled | `project`, `task` |
| `project.milestone.achieved` | A milestone is achieved, once | `project`, `milestone` |
| `project.budget.threshold_reached` | The project's actuals reach its threshold or 100% of the budget | `project`, `percent` |
| `project.change_order.approved` | A change order is approved and applied to the budget | `project`, `changeOrder` (without its amount) |
| `project.closed` | A project is closed | `project` |

The events that happen once for a record (created, closed, a milestone achieved, a change order approved) keep one event id, so a receiver drops a repeat.

## Audit Trail

With Orchard Core's Audit Trail on, the **Projects** category records projects added, changed (with the budget) and removed, status changes, baselines captured and change orders changed, as the person who made them.
